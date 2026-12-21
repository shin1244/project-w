// The recorded effects in audio/sfx/<Name>.wav, all CC0 (audio/sfx/CREDITS.md).
// MaxVoices and MinGap keep a big fight readable; Priority decides which sound may cut another
// off when every voice is busy (higher wins).
public sealed record SoundDef(string Name, float VolumeDb, int MaxVoices, float MinGap, int Priority, float PitchJitter = .05f);

public static class SoundBank
{
    public static readonly SoundDef[] All =
    {
        // Heard near the screen.
        new("hit-melee", -12, 2, .09f, 1, .08f),
        new("hit-ranged", -14, 2, .09f, 1, .08f),
        new("taka-rebar", -8, 3, .08f, 2, .07f),
        new("taka-rebar-hit", -10, 2, .07f, 1, .09f),
        new("taka-mortar", -5, 2, .14f, 3, .05f),
        new("taka-mortar-hit", -4, 2, .14f, 3, .06f),
        new("artillery-mobile", -8, 2, .10f, 2, .06f),
        new("artillery-mobile-hit", -9, 2, .10f, 2, .07f),
        new("artillery-siege", -3, 2, .22f, 4, .04f),
        new("artillery-siege-hit", -2, 2, .22f, 4, .05f),
        new("rammer-swing", -10, 2, .12f, 1, .07f),
        new("rammer-slam", -5, 2, .10f, 3, .06f),
        new("rammer-drop", -9, 2, .14f, 2, .05f),
        new("rammer-drop-hit", -3, 2, .16f, 4, .05f),
        new("ash-weld", -11, 2, .25f, 1, .06f),
        new("ash-crane-tether", -8, 2, .25f, 2, .05f),
        new("ash-deploy", -9, 1, .40f, 2, .04f),
        new("death-soldier", -10, 1, .25f, 2),
        new("death-machine", -6, 2, .2f, 3, .04f),
        new("ram-impact", -2, 1, .3f, 5, .02f),
        // Heard by everyone wherever the camera is.
        new("tribute-channel", -8, 1, .5f, 4, 0),
        new("tribute-break", -6, 1, .5f, 4, 0),
        new("ram-depart", -6, 1, 1f, 5, 0),
        // The interface: a short clockwork wind when the commander switches panels. Lowest priority,
        // so it never cuts off an alert.
        new("panel-switch", -12, 1, .08f, 0, .03f),
        new("zone-tick", -23, 1, .095f, 0),
        new("zone-gather", -12, 2, .06f, 0),
        new("zone-store", -13, 2, .06f, 0),
        new("zone-erase", -14, 2, .06f, 0),
    };

    // A unit's attack. Minions, workers and healers stay silent, so lanes
    // that fight all game do not drown out the fights the players make.
    public static string Swing(uint type, UnitActivity activity, bool deployed = false) => activity != UnitActivity.Attack ? null : type switch
    {
        UnitCatalog.Archer => deployed ? "taka-mortar" : "taka-rebar",
        UnitCatalog.SteamArtillery => deployed ? "artillery-siege" : "artillery-mobile",
        UnitCatalog.Knight => deployed ? "rammer-drop" : "rammer-swing",
        UnitCatalog.HeroMarshal or UnitCatalog.HeroRanger => "hit-ranged",
        UnitCatalog.HeroTest or UnitCatalog.HeroGolem or
            UnitCatalog.JungleBoar or UnitCatalog.JungleTreant => "hit-melee",
        _ => null
    };

    // Minions die without a sound so lanes stay quiet.
    public static string Death(uint type) =>
        UnitCatalog.IsMinion(type) ? null : UnitCatalog.IsMechanical(type) ? "death-machine" : "death-soldier";
}
