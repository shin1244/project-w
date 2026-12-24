using System.Globalization;

// TRAIN_DEF: the server's terms for one unit. Crews is how many crews walk into the building and become the
// unit together (0: made from resources alone, like the HQ's crew; workshop machines take a crew). Seconds is the base production time, which runs
// once the crew and its loads are in. PerCrewSeconds and PerCrewWood are what each of the commander's crews adds
// to the base Seconds and Wood (TRAIN_TIME carries the current time and price).
public readonly record struct TrainingDefinition(uint UnitType, uint BuildingType, long Wood, long Oil, double Seconds, int Crews,
    double PerCrewSeconds = 0, long PerCrewWood = 0)
{
    // A sanity bound on the crew a message may name, not a game rule.
    private const int MaxCrews = 9;


    public static bool TryParse(string[] parts, out TrainingDefinition definition)
    {
        definition = default;
        if (parts.Length != 9 || parts[0] != "TRAIN_DEF" ||
            !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint unit) || !UnitCatalog.IsTrainable(unit) ||
            !uint.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out uint building) ||
            building is not (BuildingCatalog.TownHall or BuildingCatalog.Barracks or BuildingCatalog.Workshop) ||
            !long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out long wood) ||
            !long.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out long oil) ||
            !TryParseSeconds(parts[5], out double seconds) ||
            !int.TryParse(parts[6], NumberStyles.None, CultureInfo.InvariantCulture, out int crews) || crews > MaxCrews ||
            !TryParseSeconds(parts[7], out double perCrew) ||
            !long.TryParse(parts[8], NumberStyles.None, CultureInfo.InvariantCulture, out long perCrewWood)) return false;
        definition = new(unit, building, wood, oil, seconds, crews, perCrew, perCrewWood);
        return true;
    }

    private static bool TryParseSeconds(string text, out double seconds) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) && double.IsFinite(seconds) && seconds >= 0;
}

// TRAIN_TIME unitType seconds crews wood: what a unit whose time or price grows with the commander's crews would
// take and cost if started now, and the crews on the map the server counted. Sent only to that commander.
public readonly record struct TrainingTime(uint UnitType, double Seconds, int Crews, long Wood)
{
    public static bool TryParse(string[] parts, out TrainingTime time)
    {
        time = default;
        if (parts.Length != 5 || parts[0] != "TRAIN_TIME" ||
            !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint unit) || !UnitCatalog.IsTrainable(unit) ||
            !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) || !double.IsFinite(seconds) || seconds < 0 ||
            !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int crews) ||
            !long.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out long wood)) return false;
        time = new(unit, seconds, crews, wood);
        return true;
    }
}
