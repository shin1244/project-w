using System;
using System.Globalization;

// TRAIN_DEF: the server's terms for one unit. FromWorker units are made by a worker walking into the building.
public readonly record struct TrainingDefinition(uint UnitType, uint BuildingType, long Wood, long Oil, double Seconds, bool FromWorker)
{
    public static bool TryParse(string[] parts, out TrainingDefinition definition)
    {
        definition = default;
        if (parts.Length != 7 || parts[0] != "TRAIN_DEF" ||
            !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint unit) || !UnitCatalog.IsTrainable(unit) ||
            !uint.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out uint building) ||
            building is not (BuildingCatalog.TownHall or BuildingCatalog.Barracks or BuildingCatalog.Workshop) ||
            !long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out long wood) ||
            !long.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out long oil) ||
            !double.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) ||
            !double.IsFinite(seconds) || seconds <= 0 || parts[6] is not ("0" or "1")) return false;
        definition = new(unit, building, wood, oil, seconds, parts[6] == "1");
        return true;
    }
}
