using System.Globalization;

// TEAM_EXP team level current required totalCentis. Shared progress is delivered
// to that team's players and to spectators; the lifetime total continues at max level.
public readonly record struct TeamExperienceSnapshot(uint Team, int Level, long Current, long Required, long TotalCentis)
{
    public bool IsMaxLevel => Required == 0;
    public string TotalExperienceText => (TotalCentis / 100m).ToString("0.##", CultureInfo.InvariantCulture);

    public static bool TryRead(MessageReader fields, out TeamExperienceSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.Count(), fields.Amount(), fields.Amount(), fields.Amount());
        return fields.Done && snapshot.Team is 1 or 2 && snapshot.Level >= 1 &&
            (snapshot.Required == 0 ? snapshot.Current == 0 : snapshot.Current < snapshot.Required);
    }
}
