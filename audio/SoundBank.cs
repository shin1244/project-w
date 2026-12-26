// The recorded effects in audio/sfx/<Name>.wav, all CC0 (audio/sfx/CREDITS.md).
// MaxVoices and MinGap keep a big fight readable; Priority decides which sound may cut another
// off when every voice is busy (higher wins).
// File is the recording when it is not the sound's own name, and Pitch how fast it plays.
public sealed record SoundDef(string Name, float VolumeDb, int MaxVoices, float MinGap, int Priority, float PitchJitter = .05f,
    string File = null, float Pitch = 1)
{
    public string Path => $"res://audio/sfx/{File ?? Name}.wav";
}

public static class SoundBank
{
    public static readonly SoundDef[] All =
    {
        // Heard near the screen.
        new("hit-melee", -10, 2, .09f, 1, .08f),
        new("hit-ranged", -8, 2, .09f, 1, .08f),
        new("taka-rebar", -10, 3, .08f, 2, .07f),
        new("taka-rebar-hit", -10, 2, .07f, 1, .09f),
        new("taka-mortar", -10, 2, .14f, 3, .05f),
        new("taka-mortar-hit", -10, 2, .14f, 3, .06f),
        new("artillery-mobile", -10, 2, .10f, 2, .06f),
        new("artillery-mobile-hit", -11, 2, .10f, 2, .07f),
        new("artillery-siege", -10, 2, .22f, 4, .04f),
        new("artillery-siege-hit", -9, 2, .22f, 4, .05f),
        new("rammer-swing", -12, 2, .12f, 1, .07f),
        new("rammer-slam", -9, 2, .10f, 3, .06f),
        new("rammer-drop", -10, 2, .14f, 2, .05f),
        new("rammer-drop-hit", -9, 2, .16f, 4, .05f),
        new("ash-weld", -13, 2, .25f, 1, .06f),
        new("ash-crane-tether", -13, 2, .25f, 2, .05f),
        new("ash-deploy", -11, 1, .40f, 2, .04f),
        new("death-soldier", -8, 1, .25f, 2),
        new("death-machine", -6, 2, .2f, 3, .04f),
        new("ram-impact", -1, 1, .3f, 5, .02f),
        new("building-fall", -4, 1, .3f, 4, .04f, File: "death-machine", Pitch: .7f),
        // Heard wherever the camera is.
        new("base-attack", -9, 1, 1f, 5, 0),
        new("pilot-attack", -6, 1, 1f, 5, 0),
        new("research-done", -3, 1, .5f, 3, 0),
        new("ping-danger", -6, 1, .3f, 3, 0),
        new("ping-attack", 1, 1, .3f, 2, 0),
        new("ping-going", -12, 1, .3f, 2, 0),
        new("ping-crate", -3, 1, .3f, 2, 0),
        new("tribute-channel", -5, 1, .5f, 4, 0),
        new("tribute-break", -1, 1, .5f, 4, 0),
        new("ram-depart", -2, 1, 1f, 5, 0),
        // The player asked for something that cannot be done.
        new("denied", -9, 1, .25f, 1, .03f),
        // The interface: a short clockwork wind when the commander switches panels. Lowest priority,
        // so it never cuts off an alert.
        new("panel-switch", -12, 1, .08f, 0, .03f),
        new("zone-tick", -23, 1, .095f, 0),
        new("zone-gather", -12, 2, .06f, 0),
        new("zone-store", -13, 2, .06f, 0),
        new("zone-erase", -14, 2, .06f, 0),
    };

    // A unit's attack. Gears, crews and healers stay silent, so lanes
    // that fight all game do not drown out the fights the players make.
    public static string Swing(uint type, UnitActivity activity, bool deployed = false) => activity != UnitActivity.Attack ? null : type switch
    {
        UnitCatalog.Nailer => deployed ? "taka-mortar" : "taka-rebar",
        UnitCatalog.PourCannon => deployed ? "artillery-siege" : "artillery-mobile",
        UnitCatalog.Rammer => deployed ? "rammer-drop" : "rammer-swing",
        UnitCatalog.PilotMarshal or UnitCatalog.PilotRanger => "hit-ranged",
        UnitCatalog.PilotWolf or UnitCatalog.PilotGolem or
            UnitCatalog.JungleBoar or UnitCatalog.JungleTreant => "hit-melee",
        _ => null
    };

    public static string Ping(TeamSignalKind kind) => kind switch
    {
        TeamSignalKind.Attack => "ping-attack",
        TeamSignalKind.Danger => "ping-danger",
        TeamSignalKind.Going => "ping-going",
        _ => "ping-crate"
    };

    // Gears die without a sound so lanes stay quiet.
    public static string Death(uint type) =>
        UnitCatalog.IsGear(type) ? null : UnitCatalog.IsMechanical(type) ? "death-machine" : "death-soldier";
}
