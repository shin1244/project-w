using Godot;

// Team signals (pings). The server relays them only to the sender's team and spectators
// (project-w-server docs/signals.md); the client shows them and never decides who sees one.
// The order is the server's (internal/wire/schema.txt).
public enum TeamSignalKind { Attack, Danger, Going, Crate }

public static class TeamSignalKinds
{
    public static string Label(TeamSignalKind kind) => kind switch
    {
        TeamSignalKind.Attack => Lang.T("여기 공격"),
        TeamSignalKind.Danger => Lang.T("위험"),
        TeamSignalKind.Going => Lang.T("가는 중"),
        _ => Lang.T("상자 배달 요청"),
    };

    public static Color Color(TeamSignalKind kind) => kind switch
    {
        TeamSignalKind.Attack => new Color("ff5a45"),
        TeamSignalKind.Danger => new Color("ffc23d"),
        TeamSignalKind.Going => new Color("5fd6ff"),
        _ => new Color("d9a35c"),
    };
}

// SIGNAL sender kind x z target (target 0 when the signal marks only a point).
public readonly record struct SignalSnapshot(uint Sender, TeamSignalKind Kind, Vector3 Position, uint TargetId)
{
    public static bool TryRead(MessageReader fields, out SignalSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), (TeamSignalKind)fields.Word(4), fields.Point(), fields.UInt());
        return fields.Done && snapshot.Sender != 0;
    }
}
