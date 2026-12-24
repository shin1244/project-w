public enum MatchEndReason { TimeLimit, BothBases, BaseDestroyed }

public sealed record MatchResultSnapshot(uint Winner, MatchEndReason Reason, uint Seconds)
{
    public string Title(uint localTeam) => Winner == 0 ? Lang.T("무승부") : localTeam == 0 ? Lang.F("{0}팀 승리", Winner) :
        Winner == localTeam ? Lang.T("승리") : Lang.T("패배");
    public string Description => Reason switch
    {
        MatchEndReason.BothBases => Lang.T("두 팀의 본진이 동시에 파괴되었습니다."),
        MatchEndReason.TimeLimit => Lang.T("제한 시간이 지나 경기가 종료되었습니다."),
        _ => Lang.F("{0}팀의 본진이 파괴되었습니다.", Winner == 1 ? 2 : 1)
    };

    public static bool TryRead(MessageReader fields, out MatchResultSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), (MatchEndReason)fields.Word(3), fields.UInt());
        return fields.Done && snapshot.Winner <= 2 && snapshot.Winner == 0 == (snapshot.Reason != MatchEndReason.BaseDestroyed);
    }
}
