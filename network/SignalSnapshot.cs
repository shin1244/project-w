using Godot;
using System.Globalization;

// Team signals (pings). The server relays them only to the sender's team and spectators
// (project-w-server docs/signals.md); the client shows them and never decides who sees one.
public enum TeamSignalKind { Attack, Danger, Going, Crate }

public static class TeamSignalKinds
{
    public static string Wire(TeamSignalKind kind) => kind switch
    {
        TeamSignalKind.Attack => "ATTACK",
        TeamSignalKind.Danger => "DANGER",
        TeamSignalKind.Going => "GOING",
        _ => "CRATE",
    };

    public static bool TryParse(string wire, out TeamSignalKind kind)
    {
        kind = wire switch
        {
            "ATTACK" => TeamSignalKind.Attack,
            "DANGER" => TeamSignalKind.Danger,
            "GOING" => TeamSignalKind.Going,
            "CRATE" => TeamSignalKind.Crate,
            _ => (TeamSignalKind)(-1),
        };
        return kind >= 0;
    }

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
    public static bool TryParse(string[] p, out SignalSnapshot snapshot)
    {
        snapshot = default;
        if (p.Length != 6 || p[0] != "SIGNAL" || !WireNumber.UInt(p[1], out uint sender) || sender == 0 ||
            !TeamSignalKinds.TryParse(p[2], out TeamSignalKind kind) ||
            !float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) || !float.IsFinite(x) ||
            !float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) || !float.IsFinite(z) ||
            !WireNumber.UInt(p[5], out uint target)) return false;
        snapshot = new(sender, kind, new Vector3(x, 0, z), target);
        return true;
    }
}
