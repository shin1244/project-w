using System;
using System.Globalization;

// TRAIN_DEF: the server's terms for one unit. FromWorker units are made by a worker walking into the building.
// Seconds is the base production time (0: out the moment the worker and its loads are in), PerHeadSeconds is
// added for each worker and army unit the commander has (TRAIN_TIME carries the current total), and
// RestSeconds is how long the building waits after the unit comes out before the next one.
public readonly record struct TrainingDefinition(uint UnitType, uint BuildingType, long Wood, long Oil, double Seconds, bool FromWorker,
    double PerHeadSeconds = 0, double RestSeconds = 0)
{
    public static bool TryParse(string[] parts, out TrainingDefinition definition)
    {
        definition = default;
        if (parts.Length != 9 || parts[0] != "TRAIN_DEF" ||
            !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint unit) || !UnitCatalog.IsTrainable(unit) ||
            !uint.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out uint building) ||
            building is not (BuildingCatalog.TownHall or BuildingCatalog.Barracks or BuildingCatalog.Workshop) ||
            !long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out long wood) ||
            !long.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out long oil) ||
            !TryParseSeconds(parts[5], out double seconds) || parts[6] is not ("0" or "1") ||
            !TryParseSeconds(parts[7], out double perHead) || !TryParseSeconds(parts[8], out double rest)) return false;
        definition = new(unit, building, wood, oil, seconds, parts[6] == "1", perHead, rest);
        return true;
    }

    private static bool TryParseSeconds(string text, out double seconds) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) && double.IsFinite(seconds) && seconds >= 0;
}

// TRAIN_TIME unitType seconds headcount: what a unit whose time grows with headcount would take if started now,
// and the commander's workers and army units the server counted. Sent only to that commander.
public readonly record struct TrainingTime(uint UnitType, double Seconds, int Headcount)
{
    public static bool TryParse(string[] parts, out TrainingTime time)
    {
        time = default;
        if (parts.Length != 4 || parts[0] != "TRAIN_TIME" ||
            !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint unit) || !UnitCatalog.IsTrainable(unit) ||
            !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) || !double.IsFinite(seconds) || seconds < 0 ||
            !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int headcount)) return false;
        time = new(unit, seconds, headcount);
        return true;
    }
}
