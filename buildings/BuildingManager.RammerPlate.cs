using System.Collections.Generic;

public partial class BuildingManager
{
    private readonly Dictionary<uint, RammerPlateSnapshot> _rammerPlate = new();
    public RammerPlateSnapshot? RammerPlate(uint team) => _rammerPlate.TryGetValue(team, out var state) ? state : null;

    // The plate research shares the forge with the attack and health levels: one research per forge at a time.
    public bool ForgeBusy(Building forge) => forge != null && forge.BuildingType == BuildingCatalog.Forge &&
        (ArmyUpgrade(forge.SideId).ForgeBusy(forge.BuildingId) ||
         RammerPlate(forge.SideId) is { Researching: true } plate && plate.ForgeId == forge.BuildingId);

    public void HandleRammerPlate(MessageReader fields)
    {
        if (!RammerPlateSnapshot.TryRead(fields, out var state)) return;
        bool finished = ResearchSounds.Finished(RammerPlate(state.Team), state);
        _rammerPlate[state.Team] = state;
        if (finished) ResearchFinished?.Invoke(state.Team);
        RefreshWork();
        RequirementsChanged?.Invoke();
        ProductionChanged?.Invoke();
    }
}
