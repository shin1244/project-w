// TEAM_RESPAWN playerId tick: 같은 편 다른 플레이어의 파일럿이 부활할 틱. 팀원 창이 남은 시간을 그린다.
public readonly record struct TeamRespawnSnapshot(uint PlayerId, uint Tick)
{
    public static bool TryRead(MessageReader fields, out TeamRespawnSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.UInt());
        return fields.Done && snapshot.PlayerId != 0;
    }
}
