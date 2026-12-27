using System;
using System.Collections.Generic;

public partial class BuildingManager
{
    private readonly Dictionary<uint, TeamTierSnapshot> _teamTiers = new();
    private readonly Dictionary<uint, ArmyUpgradeSnapshot> _armyUpgrades = new();
    private readonly SortedDictionary<uint, GearUpgradeStep> _gearUpgradeSteps = new();
    // A team's HQ upgrade or research has just finished (the join snapshot does not count).
    public event Action<uint> ResearchFinished;
    public long CommanderWood { get; private set; }
    public long CommanderOil { get; private set; }
    public TeamTierSnapshot TeamTier(uint team) => _teamTiers.GetValueOrDefault(team, new(team, 1, 0, 0, 0, 0));
    public bool IsTownHallUpgrading(Building building) => building != null &&
        building.BuildingType == BuildingCatalog.TownHall && TeamTier(building.SideId) is { Upgrading: true } state && state.HallId == building.BuildingId;

    public void HandleTeamTier(MessageReader fields)
    {
        if (!TeamTierSnapshot.TryRead(fields, out var state)) return;
        bool finished = ResearchSounds.Finished(TeamTier(state.Team), state);
        _teamTiers[state.Team] = state;
        if (finished) ResearchFinished?.Invoke(state.Team);
        RefreshWork();
        RequirementsChanged?.Invoke();
        ProductionChanged?.Invoke();
    }

    public ArmyUpgradeSnapshot ArmyUpgrade(uint team) => _armyUpgrades.GetValueOrDefault(team, ArmyUpgradeSnapshot.Empty(team));

    public void HandleArmyUpgrade(MessageReader fields)
    {
        if (!ArmyUpgradeSnapshot.TryRead(fields, out var state)) return;
        bool finished = ResearchSounds.Finished(ArmyUpgrade(state.Team), state);
        _armyUpgrades[state.Team] = state;
        if (finished) ResearchFinished?.Invoke(state.Team);
        RefreshWork();
        RequirementsChanged?.Invoke();
        ProductionChanged?.Invoke();
    }

    // Fixed per-level forge research gains of each lane gear type, in type order.
    public IEnumerable<GearUpgradeStep> GearUpgradeSteps => _gearUpgradeSteps.Values;

    public void HandleGearUpgradeStep(MessageReader fields)
    {
        if (!GearUpgradeStep.TryRead(fields, out var step)) return;
        _gearUpgradeSteps[step.UnitType] = step;
        ProductionChanged?.Invoke();
    }

    public void HandleCommanderStock(StockSnapshot stock)
    {
        if (stock.Resource == (uint)ResourceType.Wood) CommanderWood = stock.Amount;
        else if (stock.Resource == (uint)ResourceType.Oil) CommanderOil = stock.Amount;
        else return;
        RequirementsChanged?.Invoke();
    }

    public void ResetTeamTiers()
    {
        _teamTiers.Clear();
        _armyUpgrades.Clear();
        _gearUpgradeSteps.Clear();
        _rammerPlate.Clear();
        _itemResearch.Clear();
        CommanderWood = 0;
        CommanderOil = 0;
        RefreshWork();
        RequirementsChanged?.Invoke();
        ProductionChanged?.Invoke();
    }
}
