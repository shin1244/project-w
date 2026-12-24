// HEALING healer target: the ally a quack doctor mends now; target 0 while it mends nobody.
public readonly record struct HealingSnapshot(uint UnitId, uint TargetId)
{
    public static bool TryRead(MessageReader fields, out HealingSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.UInt());
        return fields.Done && snapshot.UnitId != snapshot.TargetId;
    }
}
