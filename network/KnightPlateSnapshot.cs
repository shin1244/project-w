using System.Globalization;

// KNIGHT_PLATE team unlocked forgeID remainingSeconds totalSeconds wood oil researchSeconds hp armor.
// The forge research that gives every knight of the team more maximum health and armor once.
public readonly record struct KnightPlateSnapshot(uint Team, bool Unlocked, uint ForgeId, int Remaining, int Total,
    int Wood, int Oil, int ResearchSeconds, double Hp, double Armor)
{
    public bool Researching => ForgeId != 0;
    public double Percent => Total > 0 ? 100.0 * (Total - Remaining) / Total : 0;

    public static bool TryParse(string[] p, out KnightPlateSnapshot snapshot)
    {
        snapshot = default;
        if (p.Length != 11 || p[0] != "KNIGHT_PLATE" ||
            !WireNumber.UInt(p[1], out uint team) || team is < 1 or > 2 || p[2] is not ("0" or "1") ||
            !WireNumber.UInt(p[3], out uint forge) || !Int(p[4], out int remaining) || !Int(p[5], out int total) ||
            remaining > total || !Int(p[6], out int wood) || !Int(p[7], out int oil) ||
            !Int(p[8], out int seconds) || seconds <= 0 || !Number(p[9], out double hp) || !Number(p[10], out double armor) ||
            hp + armor <= 0 || (forge == 0 ? remaining != 0 || total != 0 : total <= 0 || p[2] == "1")) return false;
        snapshot = new(team, p[2] == "1", forge, remaining, total, wood, oil, seconds, hp, armor);
        return true;
    }

    private static bool Int(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private static bool Number(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value) && value >= 0;
}
