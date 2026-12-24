using System.Linq;

// 조합과 가격은 서버 스냅샷만 사용한다. 클라이언트는 구매 요청 후 새 리비전을 기다린다.
public readonly record struct GearRulesSnapshot(int MaxSlots, int IntervalSeconds)
{
    public const int SupportedSlotLimit = 64;

    public static bool TryRead(MessageReader fields, out GearRulesSnapshot snapshot)
    {
        snapshot = new(fields.Count(), (int)fields.Float());
        return fields.Done && snapshot.MaxSlots is >= 1 and <= SupportedSlotLimit && snapshot.IntervalSeconds >= 1;
    }
}

public readonly record struct GearExperienceRuleSnapshot(int BaseSlots, int ReductionPerSlot)
{
    public int PercentForCount(int count) => System.Math.Max(0, 100 - System.Math.Max(0, count - BaseSlots) * ReductionPerSlot);

    public static bool TryRead(MessageReader fields, out GearExperienceRuleSnapshot snapshot)
    {
        snapshot = new(fields.Count(), fields.Count());
        return fields.Done && snapshot.BaseSlots is >= 1 and <= GearRulesSnapshot.SupportedSlotLimit && snapshot.ReductionPerSlot <= 100;
    }
}

public readonly record struct GearOptionSnapshot(uint UnitType, uint ResourceId, long ReplaceCost, long AddCost)
{
    public static bool TryRead(MessageReader fields, out GearOptionSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.UInt(), fields.Amount(), fields.Amount());
        return fields.Done && UnitCatalog.IsGear(snapshot.UnitType);
    }
}

// GEAR_UPGRADE type fromType tier radius percent resourceId amount [resourceId amount...]:
// what a slot of fromType becomes, once, after the HQ reaches tier. Never a new slot.
// Radius and percent only describe the effect; the server applies it.
public readonly record struct GearCost(uint Resource, long Amount);

public readonly record struct GearUpgradeSnapshot(uint UnitType, uint FromType, int Tier, double Radius, double Percent,
    GearCost[] Costs)
{
    public static bool TryRead(MessageReader fields, out GearUpgradeSnapshot snapshot)
    {
        uint type = fields.UInt(), from = fields.UInt();
        int tier = fields.Count();
        float radius = fields.Float(), percent = fields.Float();
        var costs = new GearCost[fields.Entries()];
        for (int i = 0; i < costs.Length; i++) costs[i] = new(fields.UInt(), fields.Amount());
        snapshot = new(type, from, tier, radius, percent, costs);
        return fields.Done && UnitCatalog.IsGear(type) && UnitCatalog.IsGear(from) && from != type && tier is >= 1 and <= 3 &&
            radius >= 0 && percent >= 0 && costs.Length > 0 && costs.Select(cost => cost.Resource).Distinct().Count() == costs.Length;
    }
}

// GEAR_ADD_COST resource amount: what one extra slot costs (에테르 today). Commanders only.
public readonly record struct GearAddCostSnapshot(uint ResourceId, long Amount)
{
    public static bool TryRead(MessageReader fields, out GearAddCostSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.Amount());
        return fields.Done;
    }
}

public readonly record struct GearLaneSnapshot(int LaneIndex, uint Revision, uint[] UnitTypes)
{
    public static bool TryRead(MessageReader fields, out GearLaneSnapshot snapshot)
    {
        int lane = (int)fields.UInt();
        uint revision = fields.UInt();
        var types = new uint[fields.Entries()];
        for (int i = 0; i < types.Length; i++) types[i] = fields.UInt();
        snapshot = new(lane, revision, types);
        return fields.Done && types.Length <= GearRulesSnapshot.SupportedSlotLimit && types.All(UnitCatalog.IsGear);
    }
}

public readonly record struct GearWaveSnapshot(uint NextWaveTick)
{
    public static bool TryRead(MessageReader fields, out GearWaveSnapshot snapshot)
    {
        snapshot = new(fields.UInt());
        return fields.Done;
    }
}
