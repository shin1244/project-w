using System;
using System.Globalization;

// TRAIN_DEF: the server's terms for one unit. Workers is how many workers walk into the building and become the
// unit together (0: made from resources alone, like the HQ's worker; workshop machines take a crew). Seconds is the base production time (0: out the moment the worker and its loads are in), PerHeadSeconds is
// added for each worker and army unit the commander has (TRAIN_TIME carries the current total),
// RestSeconds is how long the building waits after the unit comes out before the next one, and PerWorkerWood is
// the wood each of the commander's workers on the map adds to the base Wood (TRAIN_TIME carries the current price).
public readonly record struct TrainingDefinition(uint UnitType, uint BuildingType, long Wood, long Oil, double Seconds, int Workers,
    double PerHeadSeconds = 0, double RestSeconds = 0, long PerWorkerWood = 0)
{
    // A sanity bound on the crew a message may name, not a game rule.
    private const int MaxWorkers = 9;

    public bool FromWorker => Workers > 0;

    public static bool TryParse(string[] parts, out TrainingDefinition definition)
    {
        definition = default;
        if (parts.Length != 10 || parts[0] != "TRAIN_DEF" ||
            !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint unit) || !UnitCatalog.IsTrainable(unit) ||
            !uint.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out uint building) ||
            building is not (BuildingCatalog.TownHall or BuildingCatalog.Barracks or BuildingCatalog.Workshop) ||
            !long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out long wood) ||
            !long.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out long oil) ||
            !TryParseSeconds(parts[5], out double seconds) ||
            !int.TryParse(parts[6], NumberStyles.None, CultureInfo.InvariantCulture, out int workers) || workers > MaxWorkers ||
            !TryParseSeconds(parts[7], out double perHead) || !TryParseSeconds(parts[8], out double rest) ||
            !long.TryParse(parts[9], NumberStyles.None, CultureInfo.InvariantCulture, out long perWorkerWood)) return false;
        definition = new(unit, building, wood, oil, seconds, workers, perHead, rest, perWorkerWood);
        return true;
    }

    private static bool TryParseSeconds(string text, out double seconds) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) && double.IsFinite(seconds) && seconds >= 0;
}

// TRAIN_TIME unitType seconds headcount wood: what a unit whose time or price grows with headcount would take
// and cost if started now, and the commander's workers and army units the server counted. Sent only to that commander.
public readonly record struct TrainingTime(uint UnitType, double Seconds, int Headcount, long Wood)
{
    public static bool TryParse(string[] parts, out TrainingTime time)
    {
        time = default;
        if (parts.Length != 5 || parts[0] != "TRAIN_TIME" ||
            !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint unit) || !UnitCatalog.IsTrainable(unit) ||
            !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) || !double.IsFinite(seconds) || seconds < 0 ||
            !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int headcount) ||
            !long.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out long wood)) return false;
        time = new(unit, seconds, headcount, wood);
        return true;
    }
}
