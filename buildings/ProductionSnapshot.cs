// Inside is false while the crew who becomes this unit is still walking to the building.
public readonly record struct ProductionJob(uint Id, uint UnitType, uint OwnerId, bool Inside = true);

// QUEUE: an empty queue has no jobs.
public readonly record struct ProductionSnapshot(uint BuildingId, int Percent, ProductionJob[] Jobs)
{
    public const int MaxQueue = 5;
}
