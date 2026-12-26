using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// Which moments make a sound and how many may sound at once (audio/Sfx.cs, docs/sound.md).
// Headless runs play nothing, but every sound still goes through the same admission rules.
public partial class SoundChecks : Node3D
{
    private readonly List<string> _played = new();

    public override async void _Ready()
    {
        try
        {
            Sfx sfx = Sfx.Instance;
            Check(sfx != null, "Sfx autoload runs");
            foreach (SoundDef def in SoundBank.All)
                Check(ResourceLoader.Exists(def.Path), $"{def.Name} has a sound file");
            CheckWhoMakesSound();
            CheckTributeAlerts();
            CheckAttackNews();
            CheckResearch();
            var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 40, Current = true };
            AddChild(camera);
            camera.LookAtFromPosition(new Vector3(0, 30, 20), Vector3.Zero);
            sfx.Played += (name, _) => _played.Add(name);
            CheckBuses(sfx);
            CheckVoiceLimits(sfx);
            CheckNearerSoundsWin(sfx);
            await CheckAlertsWaitTheirTurn();
            await CheckFightMakesRoom();
            Sfx.ClockOverride = null;
            GD.Print("PASS: minions stay silent, the stone and ram alert everyone once, no alert is lost to a fight or to the interface, and fights never exceed the voice limits");
            GetTree().Quit();
        }
        catch (Exception error) { Sfx.ClockOverride = null; GD.PushError(error.ToString()); GetTree().Quit(1); }
    }

    private static void CheckWhoMakesSound()
    {
        uint[] gears = { UnitCatalog.GearMelee, UnitCatalog.GearRanged, UnitCatalog.GearHealer,
            UnitCatalog.GearFurnace, UnitCatalog.GearWarden, UnitCatalog.GearArc };
        Check(gears.All(type => SoundBank.Death(type) == null && SoundBank.Swing(type, UnitActivity.Attack) == null),
            "Minions neither die nor strike with a sound");
        Check(SoundBank.Swing(UnitCatalog.Crew, UnitActivity.Attack) == null &&
            SoundBank.Swing(UnitCatalog.Rammer, UnitActivity.Gather) == null, "Only attacks by fighting units strike with a sound");
        Check(SoundBank.Swing(UnitCatalog.Rammer, UnitActivity.Attack) == "rammer-swing" &&
            SoundBank.Swing(UnitCatalog.Rammer, UnitActivity.Attack, deployed: true) == "rammer-drop" &&
            SoundBank.Swing(UnitCatalog.Nailer, UnitActivity.Attack) == "taka-rebar" &&
            SoundBank.Swing(UnitCatalog.Nailer, UnitActivity.Attack, deployed: true) == "taka-mortar" &&
            SoundBank.Swing(UnitCatalog.PourCannon, UnitActivity.Attack) == "artillery-mobile" &&
            SoundBank.Swing(UnitCatalog.PourCannon, UnitActivity.Attack, deployed: true) == "artillery-siege" &&
            SoundBank.Swing(UnitCatalog.PilotRanger, UnitActivity.Attack) == "hit-ranged" &&
            SoundBank.Swing(UnitCatalog.PilotGolem, UnitActivity.Attack) == "hit-melee", "Troops and heroes strike with a sound");
        Check(new[] { UnitCatalog.PourCannon, UnitCatalog.SiegeRam }
                .All(type => SoundBank.Death(type) == "death-machine") &&
            SoundBank.Death(UnitCatalog.Rammer) == "death-soldier" && SoundBank.Death(UnitCatalog.PilotWolf) == "death-soldier",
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

    // An attack out of sight is told once, not once per hit.
    private static void CheckAttackNews()
    {
        var news = new AttackNews();
        Vector3 hall = Vector3.Zero, near = new(AttackNews.SamePlace * .5f, 0, 0), far = new(AttackNews.SamePlace * 4, 0, 0);
        ulong now = 1000;
        Check(news.Hit(hall, seen: false, now), "The first hit out of sight is told");
        Check(!news.Hit(hall, false, now += 500) && !news.Hit(near, false, now += 500), "Later hits of the same attack are not told again");
        Check(news.Hit(far, false, now += 500), "An attack elsewhere is told on its own");
        ulong end = now + AttackNews.Reminder;
        int told = 0;
        while (now < end) if (news.Hit(hall, false, now += AttackNews.Over / 4)) told++;
        Check(told == 1, "A long attack is told once more as a reminder");
        Check(news.Hit(hall, false, now += AttackNews.Over + 1), "After a pause it is a new attack");

        // A siege across a row of buildings whose ends are too far apart to be one place.
        news.Clear();
        Vector3[] row = { hall, new(AttackNews.SamePlace * .6f, 0, 0), new(AttackNews.SamePlace * 1.2f, 0, 0) };
        end = now + AttackNews.Reminder;
        told = 0;
        for (int hit = 0; now < end; hit++, now += AttackNews.Over / 8)
            if (news.Hit(row[hit % row.Length], false, now)) told++;
        Check(told <= 2, "A siege over neighbouring buildings does not start again with every hit");

        news.Clear();
        Check(!news.Hit(hall, seen: true, now += 1000), "An attack the player is watching is not told");
        Check(!news.Hit(hall, false, now += 1000), "Nor when they look away from it");
        Check(news.Hit(far, false, now += 1000), "Watching one attack does not hide another");
        news.Clear();
        Check(news.Hit(hall, false, now += 1), "A new match starts without old attacks");
    }

    private static void CheckResearch()
    {
        TeamTierSnapshot idle = new(1, 1, 0, 0, 0, 0), upgrading = new(1, 1, 9, 2, 10, 60), done = new(1, 2, 0, 0, 0, 0);
        Check(ResearchSounds.Finished(upgrading, done) && !ResearchSounds.Finished(upgrading, idle) && !ResearchSounds.Finished(idle, done) &&
            !ResearchSounds.Finished(idle, upgrading), "An HQ upgrade sounds when it finishes, not when it starts, is cancelled or was done before joining");
        ArmyUpgradeSnapshot none = ArmyUpgradeSnapshot.Empty(1), busy = none with { MaxLevel = 3, Attack = new(5, 1, 10, 30, 0, 0, 0) },
            levelled = none with { MaxLevel = 3, AttackLevel = 1 };
        Check(ResearchSounds.Finished(busy, levelled) && !ResearchSounds.Finished(none, levelled) && !ResearchSounds.Finished(busy, none),
            "A forge level sounds when it finishes");
        Check(!ResearchSounds.Finished((ItemResearchSnapshot?)null, new ItemResearchSnapshot(1, true, 0, 0, 0, 0, 0, 1, 1)) &&
            ResearchSounds.Finished(new ItemResearchSnapshot(1, false, 5, 1, 2, 0, 0, 1, 1), new ItemResearchSnapshot(1, true, 0, 0, 0, 0, 0, 1, 1)) &&
            ResearchSounds.Finished(new RammerPlateSnapshot(1, false, 5, 1, 2, 0, 0, 1, 1, 1), new RammerPlateSnapshot(1, true, 0, 0, 0, 0, 0, 1, 1, 1)),
            "A one-time research sounds when it finishes, not when it was already done on joining");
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

    // The fight, the alerts and the interface have a bus each, and the sum is limited so that it
    // cannot clip.
    private static void CheckBuses(Sfx sfx)
    {
        IEnumerable<AudioEffect> Effects(string bus)
        {
            int index = AudioServer.GetBusIndex(bus);
            Check(index >= 0, $"The {bus} bus exists");
            for (int i = 0; i < AudioServer.GetBusEffectCount(index); i++) if (AudioServer.IsBusEffectEnabled(index, i)) yield return AudioServer.GetBusEffect(index, i);
        }
        Check(Effects(Sfx.MasterBus).LastOrDefault() is AudioEffectHardLimiter, "The master ends in a limiter");
        int Players(string bus) => sfx.GetChildren().OfType<AudioStreamPlayer>().Count(player => player.Bus == bus);
        Check(Players(Sfx.AlertBus) == Sfx.AlertVoices && Players(Sfx.InterfaceBus) == Sfx.InterfaceVoices, "Alerts and the interface play on their own buses");
        Check(sfx.GetChildren().OfType<AudioStreamPlayer3D>().All(player => player.Bus == Sfx.WorldBus && player.AttenuationFilterCutoffHz > 20000) &&
            OrderSound.Instance.GetNode<AudioStreamPlayer>("Player").Bus == Sfx.InterfaceBus, "Every player is on its bus, and distance does not dull the fight");
    }

    // What happens on screen is heard before what happens beyond its edge.
    private void CheckNearerSoundsWin(Sfx sfx)
    {
        ulong now = Sfx.ClockOverride!.Value + 5000;
        Sfx.ClockOverride = now;
        Vector3 beyond = Vector3.Zero;
        while (sfx.Audibility(beyond) > .5f) beyond.X += 1;
        Check(sfx.Audibility(beyond) > .1f, "There is a place beyond the edge that is still heard");
        _played.Clear();
        Sfx.At("artillery-siege", beyond);
        Sfx.At("artillery-siege", Vector3.Zero);
        Check(_played.Count == 2, "A distant shot does not hold back the same shot on screen");
        Sfx.At("artillery-siege", beyond);
        Check(_played.Count == 2, "The distant one still waits for the one on screen");

        // Every voice busy with small hits on screen: a great but faint shot from beyond leaves them alone.
        Sfx.ClockOverride = now += 5000;
        _played.Clear();
        SoundDef great = SoundBank.All.First(def => def.Name == "artillery-siege-hit");
        foreach (SoundDef def in SoundBank.All.Where(def => def.Priority >= 1 && def.Priority < great.Priority))
            if (sfx.PlayingWorldVoices < Sfx.WorldVoices) Sfx.At(def.Name, Vector3.Zero);
        int before = _played.Count;
        while (sfx.Audibility(beyond) * great.Priority >= 1) beyond.X += .5f;
        Check(sfx.PlayingWorldVoices == Sfx.WorldVoices, "The fight on screen fills every voice");
        Sfx.At(great.Name, beyond);
        Check(sfx.Audibility(beyond) > .1f && _played.Count == before, "A faint shot beyond the edge does not cut off the fight on screen");
        Sfx.At(great.Name, Vector3.Zero);
        Check(_played.Count == before + 1, "The same shot on screen is heard");
    }

    // Alerts that come together are heard one after the other, the most important first, and the
    // interface never takes their place.
    private async System.Threading.Tasks.Task CheckAlertsWaitTheirTurn()
    {
        ulong now = Sfx.ClockOverride!.Value + 10000;
        async System.Threading.Tasks.Task Pass(ulong milliseconds)
        {
            Sfx.ClockOverride = now += milliseconds;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        await Pass(1);
        _played.Clear();
        for (int i = 0; i < 4; i++) { Sfx.Interface("zone-store"); Sfx.Interface("panel-switch"); await Pass(70); }
        _played.Clear();
        Sfx.Alert("tribute-break");
        Sfx.Alert("tribute-channel");
        Sfx.Alert("ram-depart");
        Sfx.Alert("tribute-channel");
        Check(_played.SequenceEqual(new[] { "tribute-break" }), "The first alert sounds at once, whatever the interface is playing");
        await Pass(Sfx.AlertSpacing);
        Check(_played.SequenceEqual(new[] { "tribute-break", "ram-depart" }), "The most important waiting alert comes next");
        await Pass(Sfx.AlertSpacing);
        Check(_played.SequenceEqual(new[] { "tribute-break", "ram-depart", "tribute-channel" }), "The last one is heard too, once");
        await Pass(Sfx.AlertPatience + Sfx.AlertSpacing);
        Check(_played.Count == 3, "Nothing is repeated");

        Sfx.Alert("tribute-break");
        Sfx.Alert("tribute-channel");
        await Pass(Sfx.AlertPatience + 1);
        Check(_played.Count == 4, "News that waited too long is dropped");
        Sfx.Alert("tribute-break");
        Sfx.Alert("tribute-channel");
        Sfx.DropWaiting();
        await Pass(Sfx.AlertSpacing);
        Check(_played.Count == 5, "Leaving a match drops what has not started");
    }

    // The fight drops while an alert sounds and comes back after it.
    private async System.Threading.Tasks.Task CheckFightMakesRoom()
    {
        AudioEffectAmplify duck = null;
        int world = AudioServer.GetBusIndex(Sfx.WorldBus);
        for (int i = 0; i < AudioServer.GetBusEffectCount(world); i++) duck ??= AudioServer.GetBusEffect(world, i) as AudioEffectAmplify;
        async System.Threading.Tasks.Task<bool> Until(Func<bool> reached)
        {
            ulong limit = Time.GetTicksMsec() + 5000;
            while (!reached() && Time.GetTicksMsec() < limit) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            return reached();
        }
        Sfx.ClockOverride += 60000;
        Check(duck != null && await Until(() => duck.VolumeDb == 0), "The fight plays at its own level without an alert");
        Sfx.Interface("panel-switch");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(duck.VolumeDb == 0, "The interface does not turn the fight down");
        Sfx.Alert("ram-depart");
        Check(await Until(() => duck.VolumeDb < 0), "The fight makes room for an alert");
        Sfx.ClockOverride += 60000;
        Check(await Until(() => duck.VolumeDb == 0), "The fight comes back after the alert");
    }

    private static TributeSnapshot Parse(string line)
    {
        Check(TributeSnapshot.TryRead(ServerLines.Fields(line), out var snapshot), $"Snapshot parses: {line}");
        return snapshot;
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
