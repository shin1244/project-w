using Godot;
using System;
using System.Collections.Generic;

// Plays the recorded effects in SoundBank (docs/sound.md). A world sound is heard only near the
// screen: full volume in view, fading out within HearRange half-screens beyond the edge, and
// panned by where it is on screen. An alert is heard wherever the camera is and waits its turn
// rather than being lost. Every sound has a voice cap and a minimum gap, the world shares a few
// voices, and when all of them are busy a sound may only cut off one that matters no more than it
// does, so a large fight stays readable. The buses (default_bus_layout.tres) keep the sum from
// clipping and turn the fight down under an alert.
public partial class Sfx : Node
{
    public const int WorldVoices = 8, AlertVoices = 2, InterfaceVoices = 2;
    public const string MasterBus = "Master", WorldBus = "World", AlertBus = "Alerts", InterfaceBus = "Interface";
    private const float HearRange = 1.6f;
    private const float QuietestAudible = .05f;
    // Two alerts start at least this far apart, so both are heard. One that has waited longer than
    // AlertPatience is old news and is dropped.
    internal const ulong AlertSpacing = 700, AlertPatience = 3000;
    // While an alert sounds the fight drops by this much (dB), quickly down and gently back (dB per
    // second). Not a sidechain compressor: that one works per speaker pair, and an alert plays only
    // from the front, so on a surround device most of the fight would stay loud.
    private const float DuckDb = -8, DuckDown = 80, DuckUp = 16;
    // Headless runs have no audio output, and their dummy driver never drains stopped
    // playbacks, so the same rules run without starting the players.
    private static readonly bool Silent = DisplayServer.GetName() == "headless";

    public static Sfx Instance { get; private set; }
    // UnitWarmUp plays every attack behind the loading screen.
    public static bool Muted { get; set; }
    // Name and volume of every sound that started.
    public event Action<string, float> Played;

    // A voice counts as busy until its sound would have ended, whatever the audio thread is doing.
    private sealed class Voice
    {
        public Node Player;
        public string Name;
        // Priority, less for a world sound beyond the edge of the screen.
        public float Rank;
        public ulong Started, Until;
        public bool Playing => Now < Until;
    }

    private readonly Dictionary<string, (SoundDef Def, AudioStream[] Streams)> _sounds = new();
    private readonly Dictionary<string, (ulong At, float Rank)> _lastStart = new();
    private readonly List<Voice> _world = new(), _alerts = new(), _interface = new();
    private readonly List<(string Name, SoundDef Def, ulong Since)> _waiting = new();
    private ulong _nextAlert;
    private AudioStreamPlayer _sample;
    private AudioEffectAmplify _duck;
    private readonly RandomNumberGenerator _random = new();

    // Checks move time forward without waiting.
    internal static ulong? ClockOverride;
    private static ulong Now => ClockOverride ?? Time.GetTicksMsec();

    public int PlayingWorldVoices
    {
        get
        {
            int playing = 0;
            foreach (Voice voice in _world) if (voice.Playing) playing++;
            return playing;
        }
    }

    public override void _EnterTree() => Instance = this;

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
        // Stop and let go of every stream so no playback outlives the engine.
        foreach (Voice voice in _world) Release(voice.Player);
        foreach (Voice voice in _alerts) Release(voice.Player);
        foreach (Voice voice in _interface) Release(voice.Player);
        Release(_sample);
        _waiting.Clear();
        _sounds.Clear();
    }

    public override void _Ready()
    {
        _random.Randomize();
        foreach (SoundDef def in SoundBank.All)
            _sounds[def.Name] = (def, new[] { GD.Load<AudioStream>($"res://audio/sfx/{def.Name}.wav") });
        for (int i = 0; i < WorldVoices; i++)
        {
            var player = new AudioStreamPlayer3D
            {
                Name = $"World{i}",
                Bus = WorldBus,
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled,
                // Turns the distance low-pass off. It follows VolumeDb even without attenuation, so
                // every sound below full volume would lose its treble.
                AttenuationFilterCutoffHz = 20500,
                PanningStrength = .6f,
                DopplerTracking = AudioStreamPlayer3D.DopplerTrackingEnum.Disabled
            };
            AddChild(player);
            _world.Add(new Voice { Player = player });
        }
        AddFlat(_alerts, AlertVoices, AlertBus);
        AddFlat(_interface, InterfaceVoices, InterfaceBus);
        int world = AudioServer.GetBusIndex(WorldBus);
        for (int i = 0; i < AudioServer.GetBusEffectCount(world); i++) _duck ??= AudioServer.GetBusEffect(world, i) as AudioEffectAmplify;
        AddChild(_sample = new AudioStreamPlayer { Name = "Sample" });
    }

    private void AddFlat(List<Voice> pool, int voices, string bus)
    {
        for (int i = 0; i < voices; i++)
        {
            var player = new AudioStreamPlayer { Name = $"{bus}{i}", Bus = bus };
            AddChild(player);
            pool.Add(new Voice { Player = player });
        }
    }

    public override void _Process(double delta)
    {
        if (_waiting.Count > 0) StartWaitingAlerts();
        // An alert the player has turned down makes less room for itself.
        float target = _alerts.Exists(voice => voice.Playing) ? DuckDb * (Settings.Instance?.Volume(AlertBus) ?? 1) : 0;
        if (_duck != null && _duck.VolumeDb != target)
            _duck.VolumeDb = Mathf.MoveToward(_duck.VolumeDb, target, (float)delta * (target < _duck.VolumeDb ? DuckDown : DuckUp));
    }

    public static void At(string name, Vector3 position)
    {
        if (!Muted) Instance?.PlayWorld(name, position);
    }

    // News for the player, heard wherever the camera is.
    public static void Alert(string name) => Instance?.PlayAlert(name);

    // The answer to the player's own hand on the interface. It has its own voices, so it never
    // takes one from an alert.
    public static void Interface(string name) => Instance?.PlayInterface(name);

    // One sound of a bus on its own, so the player can hear the volume they have just set.
    public static void Sample(string bus) => Instance?.PlaySample(bus);

    // Leaving a match drops the alerts that have not started yet.
    public static void DropWaiting() => Instance?._waiting.Clear();

    // 1 inside the view, falling to 0 at HearRange half-screens from the centre.
    public float Audibility(Vector3 position)
    {
        Viewport viewport = GetViewport();
        Camera3D camera = viewport?.GetCamera3D();
        if (camera == null || camera.IsPositionBehind(position)) return 0;
        Vector2 half = viewport.GetVisibleRect().Size / 2;
        if (half.X <= 0 || half.Y <= 0) return 0;
        Vector2 offset = (camera.UnprojectPosition(position) - half) / half;
        float reach = Mathf.Max(Mathf.Abs(offset.X), Mathf.Abs(offset.Y));
        return reach <= 1 ? 1 : Mathf.Clamp(1 - (reach - 1) / (HearRange - 1), 0, 1);
    }

    private void PlayWorld(string name, Vector3 position)
    {
        if (!_sounds.TryGetValue(name, out var sound)) return;
        float audible = Audibility(position);
        if (audible < QuietestAudible) return;
        float rank = sound.Def.Priority * audible;
        if (TooSoon(name, sound.Def, rank)) return;
        Voice voice = Claim(_world, sound.Def, rank, cutsEqual: true);
        if (voice == null) return;
        var player = (AudioStreamPlayer3D)voice.Player;
        player.Stop();
        player.GlobalPosition = position;
        player.Stream = Pick(sound.Streams);
        player.VolumeDb = sound.Def.VolumeDb + Mathf.LinearToDb(audible);
        player.PitchScale = Pitch(sound.Def);
        if (!Silent) player.Play();
        Track(voice, sound.Def, rank, player.Stream, player.PitchScale, player.VolumeDb);
    }

    private void PlayAlert(string name)
    {
        if (!_sounds.TryGetValue(name, out var sound) || TooSoon(name, sound.Def, sound.Def.Priority)) return;
        // The same news is already sounding or waiting.
        if (_waiting.Exists(alert => alert.Name == name) || _alerts.Exists(voice => voice.Playing && voice.Name == name)) return;
        _waiting.Add((name, sound.Def, Now));
        StartWaitingAlerts();
    }

    // The most important alert first, then the one that has waited longest.
    private void StartWaitingAlerts()
    {
        _waiting.RemoveAll(alert => Now - alert.Since > AlertPatience);
        while (_waiting.Count > 0 && Now >= _nextAlert)
        {
            int next = 0;
            for (int i = 1; i < _waiting.Count; i++)
                if (_waiting[i].Def.Priority > _waiting[next].Def.Priority) next = i;
            SoundDef def = _waiting[next].Def;
            Voice voice = Claim(_alerts, def, def.Priority, cutsEqual: false);
            if (voice == null) return;
            _waiting.RemoveAt(next);
            _nextAlert = Now + AlertSpacing;
            PlayFlat(voice, def);
        }
    }

    private void PlayInterface(string name)
    {
        if (!_sounds.TryGetValue(name, out var sound) || TooSoon(name, sound.Def, sound.Def.Priority)) return;
        Voice voice = Claim(_interface, sound.Def, sound.Def.Priority, cutsEqual: true);
        if (voice != null) PlayFlat(voice, sound.Def);
    }

    private void PlayFlat(Voice voice, SoundDef def)
    {
        var player = (AudioStreamPlayer)voice.Player;
        player.Stop();
        player.Stream = Pick(_sounds[def.Name].Streams);
        player.VolumeDb = def.VolumeDb;
        player.PitchScale = Pitch(def);
        if (!Silent) player.Play();
        Track(voice, def, def.Priority, player.Stream, player.PitchScale, player.VolumeDb);
    }

    private void PlaySample(string bus)
    {
        SoundDef def = _sounds[bus == AlertBus ? "tribute-channel" : bus == InterfaceBus ? "panel-switch" : "artillery-siege-hit"].Def;
        _sample.Bus = bus;
        _sample.Stream = _sounds[def.Name].Streams[0];
        _sample.VolumeDb = def.VolumeDb;
        if (!Silent) _sample.Play();
        Played?.Invoke(def.Name, def.VolumeDb);
    }

    // The same sound has just started. One nearer the screen than that does not have to wait.
    private bool TooSoon(string name, SoundDef def, float rank) => _lastStart.TryGetValue(name, out var last) &&
        Now - last.At < (ulong)(def.MinGap * 1000) && rank <= last.Rank;

    // Where a sound may play: a free voice, else the one that matters least of those it may cut off
    // (the oldest among equals). At its own cap it can only replace a fainter one of its kind.
    private static Voice Claim(List<Voice> pool, SoundDef def, float rank, bool cutsEqual)
    {
        Voice free = null, victim = null, faintest = null;
        int same = 0;
        foreach (Voice voice in pool)
        {
            if (!voice.Playing) { free ??= voice; continue; }
            if (voice.Name == def.Name)
            {
                same++;
                if (faintest == null || voice.Rank < faintest.Rank) faintest = voice;
            }
            if (voice.Rank > rank || voice.Rank == rank && !cutsEqual) continue;
            if (victim == null || voice.Rank < victim.Rank || voice.Rank == victim.Rank && voice.Started < victim.Started) victim = voice;
        }
        if (same >= def.MaxVoices) return faintest.Rank < rank ? faintest : null;
        return free ?? victim;
    }

    private void Track(Voice voice, SoundDef def, float rank, AudioStream stream, float pitch, float volumeDb)
    {
        voice.Name = def.Name;
        voice.Rank = rank;
        voice.Started = Now;
        voice.Until = voice.Started + (ulong)(stream.GetLength() / pitch * 1000);
        _lastStart[def.Name] = (voice.Started, rank);
        Played?.Invoke(def.Name, volumeDb);
    }

    private static void Release(Node node)
    {
        if (node is AudioStreamPlayer3D world) { world.Stop(); world.Stream = null; }
        else if (node is AudioStreamPlayer flat) { flat.Stop(); flat.Stream = null; }
    }

    private AudioStream Pick(AudioStream[] streams) => streams[_random.RandiRange(0, streams.Length - 1)];

    private float Pitch(SoundDef def) => 1 + _random.RandfRange(-def.PitchJitter, def.PitchJitter);
}
