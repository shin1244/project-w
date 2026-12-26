// Whether a research or HQ upgrade finished between two states of the same team (docs/sound.md).
// The join snapshot has nothing before it, so it stays silent, and so does a cancelled one.
public static class ResearchSounds
{
    public static bool Finished(TeamTierSnapshot before, TeamTierSnapshot after) => before.Upgrading && after.Tier > before.Tier;

    public static bool Finished(ArmyUpgradeSnapshot before, ArmyUpgradeSnapshot after) =>
        before.Attack.Researching && after.AttackLevel > before.AttackLevel || before.Hp.Researching && after.HpLevel > before.HpLevel;

    public static bool Finished(ItemResearchSnapshot? before, ItemResearchSnapshot after) => before is { Researching: true } && after.Unlocked;

    public static bool Finished(RammerPlateSnapshot? before, RammerPlateSnapshot after) => before is { Researching: true } && after.Unlocked;
}
