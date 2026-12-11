using System.Collections.Generic;

public partial class BuildingManager
{
    private readonly Dictionary<uint, ItemResearchSnapshot> _itemResearch = new();
    public ItemResearchSnapshot? ItemResearch(uint team) => _itemResearch.TryGetValue(team, out var state) ? state : null;

    public void HandleItemResearch(string[] parts)
    {
        if (!ItemResearchSnapshot.TryParse(parts, out var state)) return;
        _itemResearch[state.Team] = state;
        RefreshWork();
        RequirementsChanged?.Invoke();
        ProductionChanged?.Invoke();
    }

    // A laboratory runs one research at a time: the wire charge, the item discount or the flame boost.
    public bool LabResearching(Building lab) => lab != null &&
        (KnightResearch(lab.SideId) is { Researching: true } knight && knight.LabId == lab.BuildingId ||
         ItemResearch(lab.SideId) is { Researching: true } item && item.LabId == lab.BuildingId ||
         FlameResearch(lab.SideId) is { Researching: true } flame && flame.LabId == lab.BuildingId);
}
