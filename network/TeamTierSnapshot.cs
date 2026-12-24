// TopTier: the server sends zero next-tier terms once the HQ reached its last tier, which
// may be below three (the demo stops at two). The old seven-field message only knew three.
public readonly record struct TeamTierSnapshot(uint Team, int Tier, uint HallId, int TargetTier, double Remaining, double Total,
    int NextWood = 0, int NextOil = 0, double NextSeconds = 0, bool TopTier = false)
{
    public bool Upgrading => TargetTier != 0;
    public bool HasUpgradeTerms => NextSeconds > 0;
    public double Percent => Total > 0 ? 100 * (1 - Remaining / Total) : 0;
    public static bool TryRead(MessageReader fields, out TeamTierSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.Count(), fields.UInt(), fields.Count(), fields.UInt(), fields.UInt(), fields.Count(), fields.Count(), fields.UInt());
        snapshot = snapshot with { TopTier = !snapshot.HasUpgradeTerms };
        var (team, tier, hall, target, remaining, total, nextWood, nextOil, _, top) = snapshot;
        return fields.Done && team is 1 or 2 && tier is >= 1 and <= 3 && remaining <= total &&
            (target == 0 ? total == 0 : hall != 0 && target == tier + 1 && target <= 3 && total > 0) &&
            (top ? nextWood == 0 && nextOil == 0 && target == 0 : tier < 3);
    }
}
