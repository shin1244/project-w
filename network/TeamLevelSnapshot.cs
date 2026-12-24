// Public level only. Opponents' detailed TEAM_EXP remains private.
public readonly record struct TeamLevelSnapshot(uint Team, int Level)
{
    public static bool TryRead(MessageReader fields, out TeamLevelSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.Count());
        return fields.Done && snapshot.Team is 1 or 2 && snapshot.Level >= 1;
    }
}
