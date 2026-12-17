using Godot;
using System.Globalization;

// ETHER id kind x z amount nextTick. 에테르 분출구(kind 0)나 떨어진 가스통(kind 1)의 지금 상태이며 모두에게 공개된다.
// amount는 남은 가스, nextTick은 예고된 다음 분출 틱(없으면 0). 다 주운 가스통은 ETHER_REMOVE로 사라진다.
public readonly record struct EtherSnapshot(uint Id, bool Canister, Vector3 Position, uint Amount, uint NextTick)
{
    public bool HasGas => Amount > 0;
    public bool Warned(uint tick) => NextTick > tick;

    public float SecondsUntilEruption(uint tick) =>
        NextTick > tick ? (NextTick - tick) / (float)InterpolationClock.TickRate : 0;

    public static bool TryParse(string[] p, out EtherSnapshot snapshot)
    {
        snapshot = default;
        if (p.Length != 7 || p[0] != "ETHER" || !WireNumber.UInt(p[1], out uint id) || id == 0 || p[2] is not ("0" or "1") ||
            !float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) || !float.IsFinite(x) ||
            !float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) || !float.IsFinite(z) ||
            !WireNumber.UInt(p[5], out uint amount) || !WireNumber.UInt(p[6], out uint next)) return false;
        bool canister = p[2] == "1";
        if (canister && (amount == 0 || next != 0)) return false;
        snapshot = new(id, canister, new Vector3(x, 0, z), amount, next);
        return true;
    }
}
