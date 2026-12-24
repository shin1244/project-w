// TRAIN_DEF: the server's terms for one unit. Crews is how many crews walk into the building and become the
// unit together (0: made from resources alone, like the HQ's crew; workshop machines take a crew). Seconds is the base production time, which runs
// once the crew and its loads are in. PerCrewSeconds and PerCrewWood are what each of the commander's crews adds
// to the base Seconds and Wood (TRAIN_TIME carries the current time and price).
public readonly record struct TrainingDefinition(uint UnitType, uint BuildingType, long Wood, long Oil, double Seconds, int Crews,
    double PerCrewSeconds = 0, long PerCrewWood = 0)
{
    // A sanity bound on the crew a message may name, not a game rule.
    private const int MaxCrews = 9;

    public static bool TryRead(MessageReader fields, out TrainingDefinition snapshot)
    {
        snapshot = new(fields.UInt(), fields.UInt(), fields.Amount(), fields.Amount(), fields.Float(), fields.Count(), fields.Float(), fields.Amount());
        return fields.Done && UnitCatalog.IsTrainable(snapshot.UnitType) &&
            snapshot.BuildingType is BuildingCatalog.TownHall or BuildingCatalog.Barracks or BuildingCatalog.Workshop &&
            snapshot.Seconds >= 0 && snapshot.Crews <= MaxCrews && snapshot.PerCrewSeconds >= 0;
    }
}

// TRAIN_TIME unitType seconds crews wood: what a unit whose time or price grows with the commander's crews would
// take and cost if started now, and the crews on the map the server counted. Sent only to that commander.
public readonly record struct TrainingTime(uint UnitType, double Seconds, int Crews, long Wood)
{
    public static bool TryRead(MessageReader fields, out TrainingTime snapshot)
    {
        snapshot = new(fields.UInt(), fields.Float(), fields.Count(), fields.Amount());
        return fields.Done && UnitCatalog.IsTrainable(snapshot.UnitType) && snapshot.Seconds >= 0;
    }
}
