// WOLF id 다음일반공격흡혈(0|1) E종료틱(0이면 비활성).
public readonly record struct WolfEffectSnapshot(uint UnitId, bool DrainReady, uint AuraUntil, int DevourAttacks = 0)
{
    public static bool TryRead(MessageReader fields, out WolfEffectSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.Bool(), fields.UInt(), fields.Count());
        return fields.Done && snapshot.UnitId != 0;
    }
}
