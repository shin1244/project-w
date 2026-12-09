using System.Globalization;

// ROAD_DEF: the server's terms for one road piece and how much faster units walk on roads.
public readonly record struct RoadDefinition(long Wood, long Oil, double Seconds, int PieceCells, int SpeedPercent, int MaxPieces)
{
    public static bool TryParse(string[] parts, out RoadDefinition definition)
    {
        definition = default;
        if (parts.Length != 7 || parts[0] != "ROAD_DEF" ||
            !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long wood) ||
            !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out long oil) ||
            !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) ||
            !double.IsFinite(seconds) || seconds <= 0 ||
            !int.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out int cells) || cells is < 1 or > 8 ||
            !int.TryParse(parts[5], NumberStyles.None, CultureInfo.InvariantCulture, out int speed) ||
            !int.TryParse(parts[6], NumberStyles.None, CultureInfo.InvariantCulture, out int maxPieces) || maxPieces < 1) return false;
        definition = new(wood, oil, seconds, cells, speed, maxPieces);
        return true;
    }
}
