using System.Collections.Generic;

public partial class BuildingManager
{
    private readonly Dictionary<uint, KnightPlateSnapshot> _knightPlate = new();
    public KnightPlateSnapshot? KnightPlate(uint team) => _knightPlate.TryGetValue(team, out var state) ? state : null;

    // The plate research shares the forge with the attack and health levels: one research per forge at a time.
    public bool ForgeBusy(Building forge) => forge != null && forge.BuildingType == BuildingCatalog.Forge &&
        (ArmyUpgrade(forge.SideId).ForgeBusy(forge.BuildingId) ||
         KnightPlate(forge.SideId) is { Researching: true } plate && plate.ForgeId == forge.BuildingId);

    public void HandleKnightPlate(string[] parts)
    {
        if (!KnightPlateSnapshot.TryParse(parts, out var state)) return;
        _knightPlate[state.Team] = state;
        RefreshWork();
        RequirementsChanged?.Invoke();
        ProductionChanged?.Invoke();
    }
}
