using Godot;

// 공개 목표의 전체 상태. 진행률은 표시용이며 수집 완료는 서버 응답으로만 확정한다.
public sealed record TributeSnapshot(
    uint EventId, bool Active, Vector3 Position, uint NextSpawnTick,
    uint CapturerId, uint CapturerTeam, uint ChannelStartTick, uint ChannelEndTick,
    uint Team1Count, uint Team2Count)
{
    public bool Channeling => Active && CapturerId != 0;
    public bool RamsMarching => !Active && NextSpawnTick == 0;

    public float Progress(uint tick) => !Channeling || ChannelEndTick <= ChannelStartTick ? 0 :
        (float)Mathf.Clamp(((double)tick - ChannelStartTick) / (ChannelEndTick - ChannelStartTick), 0, 1);

    public float RemainingSeconds(uint tick)
    {
        uint end = Active ? ChannelEndTick : NextSpawnTick;
        return end > tick ? (end - tick) / (float)InterpolationClock.TickRate : 0;
    }

    public static bool TryRead(MessageReader fields, out TributeSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.Word(2) == 1, fields.Point(), fields.UInt(), fields.UInt(), fields.UInt(), fields.UInt(), fields.UInt(),
            fields.UInt(), fields.UInt());
        return fields.Done && (snapshot.Active ? snapshot.EventId != 0 && snapshot.NextSpawnTick == 0 : snapshot.CapturerId == 0) &&
            (snapshot.CapturerId == 0 ? snapshot.CapturerTeam == 0 && snapshot.ChannelStartTick == 0 && snapshot.ChannelEndTick == 0 :
                snapshot.CapturerTeam is 1 or 2 && snapshot.ChannelEndTick > snapshot.ChannelStartTick);
    }
}
