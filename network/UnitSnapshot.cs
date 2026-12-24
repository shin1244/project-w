using Godot;

// UNIT type id owner x z team. 기어·이벤트 유닛은 owner 0으로 자동 행동하고, team 0은 중립 정글 몬스터뿐입니다.
public readonly record struct UnitSnapshot(uint UnitType, uint Id, uint OwnerId, Vector3 Position, uint Team)
{
    public static bool TryRead(MessageReader fields, out UnitSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.UInt(), fields.UInt(), fields.Point(), fields.UInt());
        return fields.Done && snapshot.Id != 0 && snapshot.OwnerId == 0 == UnitCatalog.IsAutonomous(snapshot.UnitType) &&
            snapshot.Team == 0 == UnitCatalog.IsNeutral(snapshot.UnitType);
    }
}
