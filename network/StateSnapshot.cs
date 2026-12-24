// 유닛과 포탑이 공유하는 STATE 메시지.
public readonly record struct StateSnapshot(uint Id, UnitState State)
{
    // 서버 wire.Activities의 번호 순서
    public static readonly UnitActivity[] Activities =
    {
        UnitActivity.Idle, UnitActivity.Guard, UnitActivity.Hold, UnitActivity.Gather, UnitActivity.Attack,
        UnitActivity.Build, UnitActivity.Dash, UnitActivity.Stun, UnitActivity.Channel, UnitActivity.Inside
    };
}
