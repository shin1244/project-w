using Godot;

// NUGGET id x z gold xp credit capturer team start end. 정글몹이 떨어뜨린 공개 목표이며 수집 완료는 서버가 NUGGET_REMOVE로 확정한다.
// credit 1은 고목 수호자의 큰 금덩어리(크게 그림, 2026-12-17부터 지휘관 마석 없음), 0은 가시 멧돼지의 작은 금덩어리다.
public readonly record struct GoldNuggetSnapshot(
    uint Id, Vector3 Position, uint Gold, uint Experience, bool Credit,
    uint CapturerId, uint CapturerTeam, uint ChannelStartTick, uint ChannelEndTick)
{
    public bool Channeling => CapturerId != 0;

    public float Progress(uint tick) => !Channeling || ChannelEndTick <= ChannelStartTick ? 0 :
        (float)Mathf.Clamp(((double)tick - ChannelStartTick) / (ChannelEndTick - ChannelStartTick), 0, 1);

    public float RemainingSeconds(uint tick) =>
        Channeling && ChannelEndTick > tick ? (ChannelEndTick - tick) / (float)InterpolationClock.TickRate : 0;

    public static bool TryRead(MessageReader fields, out GoldNuggetSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.Point(), (uint)fields.Count(), (uint)fields.Count(), fields.Bool(),
            fields.UInt(), fields.UInt(), fields.UInt(), fields.UInt());
        return fields.Done && snapshot.Id != 0 &&
            (snapshot.CapturerId == 0 ? snapshot.CapturerTeam == 0 && snapshot.ChannelStartTick == 0 && snapshot.ChannelEndTick == 0 :
                snapshot.CapturerTeam is 1 or 2 && snapshot.ChannelEndTick > snapshot.ChannelStartTick);
    }
}
