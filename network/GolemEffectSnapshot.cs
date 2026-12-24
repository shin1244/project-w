// GOLEM id 다음일반스킬강화(0|1). 다음에 성공한 Q/W/E 하나에만 적용된다.
public readonly record struct GolemEffectSnapshot(uint UnitId, bool EmpowerReady)
{
    public static bool TryRead(MessageReader fields, out GolemEffectSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.Bool());
        return fields.Done && snapshot.UnitId != 0;
    }
}
