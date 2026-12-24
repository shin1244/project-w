// ITEM_RESEARCH: the research lab's pilot item discount. Prices themselves arrive in the team's ITEM_CATALOG.
public readonly record struct ItemResearchSnapshot(uint Team, bool Unlocked, uint LabId, double Remaining,
    double Total, int Wood, int Oil, double ResearchSeconds, int Percent)
{
    public bool Researching => LabId != 0;
    public double Progress => Total > 0 ? 100 * (1 - Remaining / Total) : 0;

    public static bool TryRead(MessageReader fields, out ItemResearchSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.Bool(), fields.UInt(), fields.UInt(), fields.UInt(), fields.Count(), fields.Count(), fields.UInt(), fields.Count());
        return fields.Done && snapshot.Team is 1 or 2 && snapshot.Remaining <= snapshot.Total && snapshot.ResearchSeconds > 0 &&
            snapshot.Percent is >= 1 and <= 99 &&
            (snapshot.LabId == 0 ? snapshot.Total == 0 : snapshot.Total > 0 && !snapshot.Unlocked);
    }
}
