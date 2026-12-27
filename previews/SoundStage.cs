using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// Plays the game's sounds through the real Sfx node so their mix can be recorded and measured
// (docs/sound.md). Record it with --write-movie; the clock follows the recorded frames, not the wall.
//   -- --list             every sound alone, one after another
//   -- --fight            a scripted heavy fight with alerts in the middle of it
//   -- --only=a,b         only these sounds of the list
//   -- --without=Alerts   leaves a bus (World, Alerts) out of the recording but still ducks under it,
//                         so an alert and the fight behind it can be measured apart
public partial class SoundStage : Node3D
{
    private const int Fps = 30;
    private readonly List<(double At, Action Play, string Label)> _cues = new();
    private double _length;
    private int _frame, _next;

    public override void _Ready()
    {
        string[] args = OS.GetCmdlineUserArgs();
        var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 30, Current = true };
        AddChild(camera);
        camera.LookAtFromPosition(new Vector3(0, 40, 28), Vector3.Zero);
        Sfx.ClockOverride = 1_000_000;
        // Recordings are for setting levels, so they ignore the volumes this player has chosen.
        for (int i = 0; i < AudioServer.BusCount; i++) { AudioServer.SetBusVolumeDb(i, 0); AudioServer.SetBusMute(i, false); }
        if (args.FirstOrDefault(a => a.StartsWith("--without=")) is string without) LeaveOut(without[10..]);
        if (args.Contains("--fight")) Fight(); else if (args.Contains("--skirmish")) Skirmish(); else List(args.FirstOrDefault(a => a.StartsWith("--only="))?[7..].Split(','));
        _cues.Sort((a, b) => a.At.CompareTo(b.At));
    }

    public override void _ExitTree() => Sfx.ClockOverride = null;

    // Its output goes to a bus nobody hears, so everything else about the mix stays the same.
    private static void LeaveOut(string bus)
    {
        AudioServer.AddBus(1);
        AudioServer.SetBusName(1, "Unheard");
        AudioServer.SetBusMute(1, true);
        AudioServer.SetBusSend(AudioServer.GetBusIndex(bus), "Unheard");
    }

    public override void _Process(double delta)
    {
        Sfx.ClockOverride = 1_000_000 + (ulong)(_frame * 1000.0 / Fps);
        double now = _frame++ / (double)Fps;
        for (; _next < _cues.Count && _cues[_next].At <= now; _next++)
        {
            if (_cues[_next].Label != null) GD.Print($"CUE {now:0.000} {_cues[_next].Label}");
            _cues[_next].Play();
        }
        if (now >= _length) GetTree().Quit();
    }

    private void Cue(double at, string sound, float x = 0, float z = 0, string label = null) =>
        _cues.Add((at, () => Sfx.At(sound, new Vector3(x, 0, z)), label));

    private void Alert(double at, string sound) => _cues.Add((at, () => Sfx.Alert(sound), sound));

    private void List(string[] only)
    {
        double at = .5;
        foreach (SoundDef def in SoundBank.All)
        {
            if (only != null && !only.Contains(def.Name)) continue;
            string name = def.Name;
            if (IsWorld(name)) Cue(at, name, label: name); else if (IsAlert(name)) Alert(at, name); else _cues.Add((at, () => Sfx.Interface(name), name));
            at += GD.Load<AudioStream>(def.Path).GetLength() / def.Pitch + .6;
        }
        _length = at;
    }

    private static bool IsWorld(string name) => Array.FindIndex(SoundBank.All, def => def.Name == name) <=
        Array.FindIndex(SoundBank.All, def => def.Name == "building-fall");

    private static bool IsAlert(string name) => name.StartsWith("tribute-") || name.StartsWith("ping-") || name.EndsWith("-attack") || name is "ram-depart" or "research-done";

    // Fourteen heavies trading blows on one screen, with every kind of alert landing in the thick of it.
    private void Fight()
    {
        var random = new Random(7);
        void Volley(string swing, string hit, int count, double every, double travel, float spread) =>
            Blows(random, 23, swing, hit, count, every, travel, spread);
        Volley("artillery-siege", "artillery-siege-hit", 3, 3.0, .9, 18);
        Volley("taka-mortar", "taka-mortar-hit", 3, 2.2, .7, 16);
        Volley("taka-rebar", "taka-rebar-hit", 3, 1.1, .2, 16);
        Volley("rammer-swing", "rammer-slam", 3, 1.4, .35, 10);
        Volley("rammer-drop", "rammer-drop-hit", 2, 2.6, .5, 8);
        for (double at = 3; at < 23; at += 2.3) Cue(at, at % 2 < 1 ? "death-machine" : "death-soldier", (float)(random.NextDouble() * 20 - 10));
        Alert(4, "tribute-channel");
        Alert(8, "tribute-break");
        Alert(11, "ram-depart");
        Alert(15, "base-attack");
        Cue(17.5, "ram-impact", 4, label: "ram-impact");
        Cue(18, "building-fall", 4, label: "building-fall");
        Alert(19, "ping-danger");
        Alert(20.5, "ping-attack");
        Alert(22, "pilot-attack");
        _length = 25;
    }

    // Pilots at close quarters with a few heavies around them: few enough blows to hear each one.
    private void Skirmish()
    {
        var random = new Random(3);
        Blows(random, 9, "hit-melee", null, 3, 1.2, 0, 5);
        Blows(random, 9, "hit-ranged", null, 1, 1.1, 0, 7);
        Blows(random, 9, "rammer-swing", "rammer-slam", 1, 1.4, .35, 6);
        Blows(random, 9, "taka-rebar", "taka-rebar-hit", 1, 1.4, .2, 9);
        _length = 10;
    }

    private void Blows(Random random, double until, string swing, string hit, int count, double every, double travel, float spread)
    {
        for (int unit = 0; unit < count; unit++)
        {
            float x = (float)(random.NextDouble() * 2 - 1) * spread, z = (float)(random.NextDouble() * 2 - 1) * 8;
            for (double at = 1 + random.NextDouble() * every; at < until; at += every * (.96 + random.NextDouble() * .08))
            {
                Cue(at, swing, x, z);
                if (hit != null) Cue(at + travel, hit, -x * .5f, z);
            }
        }
    }
}
