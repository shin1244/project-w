// One forge research kind as the server reports it (ARMY_UPGRADE).
public readonly record struct ArmyResearchState(uint ForgeId, int TargetLevel, int Remaining, int Total, int NextWood, int NextOil,
    int NextSeconds)
{
    public bool Researching => TargetLevel != 0;
}

// GEAR_UPGRADE_STEP unitType hpPerLevel attackPerLevel: lane gears gain these fixed amounts per
// forge research level; stepPercent in ARMY_UPGRADE applies to heavies only.
public readonly record struct GearUpgradeStep(uint UnitType, float Hp, float Attack)
{
    public static bool TryRead(MessageReader fields, out GearUpgradeStep snapshot)
    {
        snapshot = new(fields.UInt(), fields.Float(), fields.Float());
        return fields.Done && UnitCatalog.IsGear(snapshot.UnitType) && snapshot.Hp >= 0 && snapshot.Attack >= 0;
    }
}

// ARMY_UPGRADE team attackLevel hpLevel stepPercent maxLevel, then ATTACK and HP:
// forgeID targetLevel remainingSeconds totalSeconds nextWood nextOil nextSeconds.
// MaxLevel 0 means no snapshot has arrived yet.
public readonly record struct ArmyUpgradeSnapshot(uint Team, int AttackLevel, int HpLevel, int StepPercent, int MaxLevel,
    ArmyResearchState Attack, ArmyResearchState Hp)
{
    public const int SupportedMaxLevel = 20;

    public static ArmyUpgradeSnapshot Empty(uint team) => new(team, 0, 0, 0, 0, default, default);
    public int Level(bool attack) => attack ? AttackLevel : HpLevel;
    public ArmyResearchState Research(bool attack) => attack ? Attack : Hp;
    public bool ForgeBusy(uint forgeId) => Attack.Researching && Attack.ForgeId == forgeId || Hp.Researching && Hp.ForgeId == forgeId;

    public static bool TryRead(MessageReader fields, out ArmyUpgradeSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.Count(), fields.Count(), fields.Count(), fields.Count(),
            ReadResearch(ref fields), ReadResearch(ref fields));
        return fields.Done && snapshot.Team is 1 or 2 && snapshot.MaxLevel is >= 1 and <= SupportedMaxLevel &&
            Valid(snapshot.Attack, snapshot.AttackLevel, snapshot.MaxLevel) && Valid(snapshot.Hp, snapshot.HpLevel, snapshot.MaxLevel);
    }

    private static ArmyResearchState ReadResearch(ref MessageReader fields) => new(fields.UInt(), fields.Count(), (int)fields.UInt(), (int)fields.UInt(),
        fields.Count(), fields.Count(), (int)fields.UInt());

    private static bool Valid(ArmyResearchState research, int level, int max) => level <= max && research.Remaining <= research.Total &&
        (research.Researching ? research.ForgeId != 0 && research.TargetLevel == level + 1 && research.Total > 0 : research.ForgeId == 0 && research.Total == 0) &&
        (level >= max ? research.NextWood == 0 && research.NextOil == 0 && research.NextSeconds == 0 :
            research.NextWood + research.NextOil > 0 && research.NextSeconds > 0);
}
