// RAMMER_PLATE team unlocked forgeID remainingSeconds totalSeconds wood oil researchSeconds hp armor.
// The forge research that gives every rammer of the team more maximum health and armor once.
public readonly record struct RammerPlateSnapshot(uint Team, bool Unlocked, uint ForgeId, int Remaining, int Total,
    int Wood, int Oil, int ResearchSeconds, double Hp, double Armor)
{
    public bool Researching => ForgeId != 0;
    public double Percent => Total > 0 ? 100.0 * (Total - Remaining) / Total : 0;

    public static bool TryRead(MessageReader fields, out RammerPlateSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.Bool(), fields.UInt(), (int)fields.UInt(), (int)fields.UInt(), fields.Count(), fields.Count(),
            (int)fields.UInt(), fields.Float(), fields.Float());
        return fields.Done && snapshot.Team is 1 or 2 && snapshot.Remaining <= snapshot.Total && snapshot.ResearchSeconds > 0 &&
            snapshot.Hp >= 0 && snapshot.Armor >= 0 && snapshot.Hp + snapshot.Armor > 0 &&
            (snapshot.ForgeId == 0 ? snapshot.Total == 0 : snapshot.Total > 0 && !snapshot.Unlocked);
    }
}
