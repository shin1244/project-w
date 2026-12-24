using Godot;

// ETHER id kind x z amount nextTick. 에테르 분출구(kind 0)나 떨어진 가스통(kind 1)의 지금 상태이며 모두에게 공개된다.
// amount는 남은 가스, nextTick은 예고된 다음 분출 틱(없으면 0). 다 주운 가스통은 ETHER_REMOVE로 사라진다.
public readonly record struct EtherSnapshot(uint Id, bool Canister, Vector3 Position, uint Amount, uint NextTick)
{
    public bool HasGas => Amount > 0;
    public bool Warned(uint tick) => NextTick > tick;

    public float SecondsUntilEruption(uint tick) =>
        NextTick > tick ? (NextTick - tick) / (float)InterpolationClock.TickRate : 0;

    public static bool TryRead(MessageReader fields, out EtherSnapshot snapshot)
    {
        uint id = fields.UInt(), kind = fields.UInt();
        snapshot = new(id, kind == 1, fields.Point(), (uint)fields.Count(), fields.UInt());
        return fields.Done && id != 0 && kind <= 1 && !(snapshot.Canister && (snapshot.Amount == 0 || snapshot.NextTick != 0));
    }
}
