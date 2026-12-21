using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// Which moments make a sound and how many may sound at once (audio/Sfx.cs, docs/sound.md).
// Headless runs play nothing, but every sound still goes through the same admission rules.
public partial class SoundChecks : Node3D
{
    private readonly List<string> _played = new();

    public override void _Ready()
    {
        try
        {
            Sfx sfx = Sfx.Instance;
            Check(sfx != null, "Sfx autoload runs");
            foreach (SoundDef def in SoundBank.All)
                Check(ResourceLoader.Exists($"res://audio/sfx/{def.Name}.wav"), $"{def.Name} has a sound file");
            CheckWhoMakesSound();
            CheckTributeAlerts();
            var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 40, Current = true };
            AddChild(camera);
            camera.LookAtFromPosition(new Vector3(0, 30, 20), Vector3.Zero);
            sfx.Played += (name, _) => _played.Add(name);
            CheckVoiceLimits(sfx);
            Sfx.ClockOverride = null;
            GD.Print("PASS: minions stay silent, the stone and ram alert everyone once, and fights never exceed the voice limits");
            GetTree().Quit();
        }
        catch (Exception error) { Sfx.ClockOverride = null; GD.PushError(error.ToString()); GetTree().Quit(1); }
    }

    private static void CheckWhoMakesSound()
    {
        uint[] minions = { UnitCatalog.MinionMelee, UnitCatalog.MinionRanged, UnitCatalog.MinionHealer,
            UnitCatalog.MinionFurnace, UnitCatalog.MinionWarden, UnitCatalog.MinionArc };
        Check(minions.All(type => SoundBank.Death(type) == null && SoundBank.Swing(type, UnitActivity.Attack) == null),
            "Minions neither die nor strike with a sound");
        Check(SoundBank.Swing(UnitCatalog.Worker, UnitActivity.Attack) == null &&
            SoundBank.Swing(UnitCatalog.Knight, UnitActivity.Gather) == null, "Only attacks by fighting units strike with a sound");
        Check(SoundBank.Swing(UnitCatalog.Knight, UnitActivity.Attack) == "rammer-swing" &&
            SoundBank.Swing(UnitCatalog.Knight, UnitActivity.Attack, deployed: true) == "rammer-drop" &&
            SoundBank.Swing(UnitCatalog.Archer, UnitActivity.Attack) == "taka-rebar" &&
            SoundBank.Swing(UnitCatalog.Archer, UnitActivity.Attack, deployed: true) == "taka-mortar" &&
            SoundBank.Swing(UnitCatalog.SteamArtillery, UnitActivity.Attack) == "artillery-mobile" &&
            SoundBank.Swing(UnitCatalog.SteamArtillery, UnitActivity.Attack, deployed: true) == "artillery-siege" &&
            SoundBank.Swing(UnitCatalog.HeroRanger, UnitActivity.Attack) == "hit-ranged" &&
            SoundBank.Swing(UnitCatalog.HeroGolem, UnitActivity.Attack) == "hit-melee", "Troops and heroes strike with a sound");
        Check(new[] { UnitCatalog.SteamArtillery, UnitCatalog.SiegeRam }
                .All(type => SoundBank.Death(type) == "death-machine") &&
            SoundBank.Death(UnitCatalog.Knight) == "death-soldier" && SoundBank.Death(UnitCatalog.HeroTest) == "death-soldier",
            "Machines and living units die with their own sound");
    }

    private static void CheckTributeAlerts()
    {
        TributeSnapshot waiting = Parse("TRIBUTE 0 WAITING 0 0 3600 0 0 0 0 0 0");
        TributeSnapshot active = Parse("TRIBUTE 1 ACTIVE 0 0 0 0 0 0 0 0 0");
        TributeSnapshot channel = Parse("TRIBUTE 1 ACTIVE 0 0 0 701 1 3600 3810 0 0");
        TributeSnapshot rival = Parse("TRIBUTE 1 ACTIVE 0 0 0 801 2 3700 3910 0 0");
        TributeSnapshot captured = Parse("TRIBUTE 1 WAITING 0 0 0 0 0 0 0 1 0");
        Check(!TributeSounds.Between(null, channel).Any() && !TributeSounds.Between(null, captured).Any(),
            "The join or reconnect snapshot makes no alert");
        Check(!TributeSounds.Between(waiting, active).Any(), "The stone appearing makes no alert");
        Check(TributeSounds.Between(active, channel).SequenceEqual(new[] { "tribute-channel" }), "A hero starting to channel alerts once");
        Check(!TributeSounds.Between(channel, channel).Any(), "The same channel repeated makes no new alert");
        Check(TributeSounds.Between(channel, active).SequenceEqual(new[] { "tribute-break" }), "An interrupted channel alerts a break");
        Check(TributeSounds.Between(channel, rival).SequenceEqual(new[] { "tribute-break", "tribute-channel" }),
            "Another hero taking over breaks the old channel and starts a new one");
        Check(TributeSounds.Between(channel, captured).SequenceEqual(new[] { "ram-depart" }),
            "A finished channel sends the rams out without a break");
    }

    private void CheckVoiceLimits(Sfx sfx)
    {
        Dictionary<string, SoundDef> defs = SoundBank.All.ToDictionary(def => def.Name);
        ulong now = 1_000_000;
        Sfx.ClockOverride = now;

        _played.Clear();
        for (int i = 0; i < 50; i++) Sfx.At("hit-melee", Vector3.Zero);
        Check(_played.Count == 1, "Hits in the same instant sound once");

        // A long fight: one hit every frame for two seconds.
        int most = 0;
        _played.Clear();
        for (int frame = 0; frame < 120; frame++)
        {
            Sfx.ClockOverride = now += 16;
            Sfx.At("hit-melee", Vector3.Zero);
            Sfx.At("hit-ranged", new Vector3(3, 0, 0));
            most = Math.Max(most, sfx.PlayingWorldVoices);
        }
        Check(most <= defs["hit-melee"].MaxVoices + defs["hit-ranged"].MaxVoices,
            "A long fight keeps each hit under its voice cap");
        Check(_played.Count(name => name == "hit-melee") <= 2000 / (int)(defs["hit-melee"].MinGap * 1000) + 1,
            "Hits respect their minimum gap");

        // Everything at once still fits the world voices, and the ram impact is never crowded out.
        Sfx.ClockOverride = now += 5000;
        _played.Clear();
        foreach (SoundDef def in SoundBank.All)
            for (int i = 0; i < 3; i++) { Sfx.ClockOverride = now += 1 + (ulong)(def.MinGap * 1000); Sfx.At(def.Name, Vector3.Zero); }
        Check(sfx.PlayingWorldVoices <= Sfx.WorldVoices, "No more than the world voices sound at once");
        Sfx.ClockOverride = now += 5000;
        for (int i = 0; i < Sfx.WorldVoices; i++) { Sfx.ClockOverride = now += 100; Sfx.At(i % 2 == 0 ? "death-soldier" : "death-machine", Vector3.Zero); }
        _played.Clear();
        Sfx.At("ram-impact", Vector3.Zero);
        Check(_played.SequenceEqual(new[] { "ram-impact" }), "A ram impact cuts in when every voice is busy with smaller sounds");

        Sfx.ClockOverride = now += 5000;
        _played.Clear();
        Sfx.At("death-machine", new Vector3(5000, 0, 5000));
        Check(_played.Count == 0, "A death far off screen is not heard");
        Sfx.Alert("ram-depart");
        Sfx.Alert("ram-depart");
        Check(_played.SequenceEqual(new[] { "ram-depart" }), "Alerts are heard anywhere, once per moment");
    }

    private static TributeSnapshot Parse(string line)
    {
        Check(TributeSnapshot.TryParse(line.Split(' '), out var snapshot), $"Snapshot parses: {line}");
        return snapshot;
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
