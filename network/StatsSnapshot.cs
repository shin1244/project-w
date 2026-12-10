using System.Globalization;

// STATS id damage range interval speed sight armor. Unknown values remain absent until the server sends them.
// Armor is what each attack hit loses on this unit (server armor.go); buildings send 0.
public readonly record struct StatsSnapshot(uint Id, float Damage, float Range, float Interval, float Speed, float Sight, float Armor = 0)
{
    public static bool TryParse(string[] parts, out StatsSnapshot snapshot)
    {
        snapshot = default;
        if (parts.Length != 8 || parts[0] != "STATS" || !uint.TryParse(parts[1], out uint id) || id == 0) return false;
        var values = new float[6];
        for (int i = 0; i < values.Length; i++)
            if (!float.TryParse(parts[i + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) ||
                !float.IsFinite(values[i]) || values[i] < 0) return false;
        snapshot = new(id, values[0], values[1], values[2], values[3], values[4], values[5]);
        return true;
    }
}
