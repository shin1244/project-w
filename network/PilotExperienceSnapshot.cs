// EXP level current required: the team's shared progress delivered to each pilot owner,
// independent of the respawned unit ID.
public readonly record struct PilotExperienceSnapshot(int Level, long Current, long Required)
{
    public bool IsMaxLevel => Required == 0;

    public static bool TryRead(MessageReader fields, out PilotExperienceSnapshot snapshot)
    {
        snapshot = new(fields.Count(), fields.Amount(), fields.Amount());
        return fields.Done && snapshot.Level >= 1 && (snapshot.Required == 0 ? snapshot.Current == 0 : snapshot.Current < snapshot.Required);
    }
}
