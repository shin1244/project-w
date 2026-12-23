using Godot;
using System;
using System.Collections.Generic;

// Plays the recorded effects in SoundBank (docs/sound.md). A world sound is heard only near the
// screen: full volume in view, fading out within HearRange half-screens beyond the edge, and
// panned by where it is on screen. An alert is heard wherever the camera is. Every sound has a
// voice cap and a minimum gap, the world shares a few voices, and when all of them are busy a
// sound may only cut off one of equal or lower priority, so a large fight stays readable.
public partial class Sfx : Node
{
    public const int WorldVoices = 8, AlertVoices = 2;
    private const float HearRange = 1.6f;
    private const float QuietestAudible = .05f;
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
        public int Priority;
        public ulong Started, Until;
        public bool Playing => Now < Until;
    }

    private readonly Dictionary<string, (SoundDef Def, AudioStream[] Streams)> _sounds = new();
    private readonly Dictionary<string, ulong> _lastStart = new();
    private readonly List<Voice> _world = new(), _alerts = new();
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
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled,
                PanningStrength = .6f,
                DopplerTracking = AudioStreamPlayer3D.DopplerTrackingEnum.Disabled
            };
            AddChild(player);
            _world.Add(new Voice { Player = player });
        }
        for (int i = 0; i < AlertVoices; i++)
        {
            var player = new AudioStreamPlayer { Name = $"Alert{i}" };
            AddChild(player);
            _alerts.Add(new Voice { Player = player });
        }
    }

    public static void At(string name, Vector3 position)
    {
        if (!Muted) Instance?.PlayWorld(name, position);
    }

    public static void Alert(string name) => Instance?.PlayAlert(name);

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
        if (audible < QuietestAudible || !Admit(name, sound.Def, _world)) return;
        Voice voice = Claim(_world, sound.Def.Priority);
        if (voice == null) return;
        var player = (AudioStreamPlayer3D)voice.Player;
        player.Stop();
        player.GlobalPosition = position;
        player.Stream = Pick(sound.Streams);
        player.VolumeDb = sound.Def.VolumeDb + Mathf.LinearToDb(audible);
        player.PitchScale = Pitch(sound.Def);
        if (!Silent) player.Play();
        Track(voice, name, sound.Def, player.Stream, player.PitchScale, player.VolumeDb);
    }

    private void PlayAlert(string name)
    {
        if (!_sounds.TryGetValue(name, out var sound) || !Admit(name, sound.Def, _alerts)) return;
        Voice voice = Claim(_alerts, sound.Def.Priority);
        if (voice == null) return;
        var player = (AudioStreamPlayer)voice.Player;
        player.Stop();
        player.Stream = Pick(sound.Streams);
        player.VolumeDb = sound.Def.VolumeDb;
        player.PitchScale = Pitch(sound.Def);
        if (!Silent) player.Play();
        Track(voice, name, sound.Def, player.Stream, player.PitchScale, player.VolumeDb);
    }

    private bool Admit(string name, SoundDef def, List<Voice> pool)
    {
        if (_lastStart.TryGetValue(name, out ulong last) && Now - last < (ulong)(def.MinGap * 1000)) return false;
        int playing = 0;
        foreach (Voice voice in pool)
            if (voice.Name == name && voice.Playing) playing++;
        return playing < def.MaxVoices;
    }

    // A free voice, else the oldest one this sound outranks or equals.
    private static Voice Claim(List<Voice> pool, int priority)
    {
        Voice oldest = null;
        foreach (Voice voice in pool)
        {
            if (!voice.Playing) return voice;
            if (voice.Priority <= priority && (oldest == null || voice.Started < oldest.Started)) oldest = voice;
        }
        return oldest;
    }

    private void Track(Voice voice, string name, SoundDef def, AudioStream stream, float pitch, float volumeDb)
    {
        voice.Name = name;
        voice.Priority = def.Priority;
        voice.Started = Now;
        voice.Until = voice.Started + (ulong)(stream.GetLength() / pitch * 1000);
        _lastStart[name] = voice.Started;
        Played?.Invoke(name, volumeDb);
    }

    private static void Release(Node node)
    {
        if (node is AudioStreamPlayer3D world) { world.Stop(); world.Stream = null; }
        else if (node is AudioStreamPlayer flat) { flat.Stop(); flat.Stream = null; }
    }

    private AudioStream Pick(AudioStream[] streams) => streams[_random.RandiRange(0, streams.Length - 1)];

    private float Pitch(SoundDef def) => 1 + _random.RandfRange(-def.PitchJitter, def.PitchJitter);
}
