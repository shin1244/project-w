using Godot;

// 충돌 연출은 명시적인 서버 이벤트에서만 재생한다. 피해/소멸은 HP/REMOVE를 따른다.
public readonly record struct RamImpactSnapshot(uint UnitId, Vector3 Position, uint Team)
{
    public static bool TryRead(MessageReader fields, out RamImpactSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.Point(), fields.UInt());
        return fields.Done && snapshot.UnitId != 0 && snapshot.Team is 1 or 2;
    }
}
