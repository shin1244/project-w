using System.Globalization;

// BUILD_DEF: the server's terms for one building a worker can build.
public readonly record struct BuildingDefinition(uint BuildingType, long Wood, long Oil, double Seconds)
{
    public static bool TryParse(string[] parts, out BuildingDefinition definition)
    {
        definition = default;
        if (parts.Length != 5 || parts[0] != "BUILD_DEF" ||
            !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint building) || !BuildingCatalog.IsPlayerBuildable(building) ||
            !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out long wood) ||
            !long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out long oil) ||
            !double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) ||
            !double.IsFinite(seconds) || seconds <= 0) return false;
        definition = new(building, wood, oil, seconds);
        return true;
    }
}
