using System.Collections.Generic;

public partial class BuildingManager
{
    private readonly Dictionary<uint, ItemResearchSnapshot> _itemResearch = new();
    public ItemResearchSnapshot? ItemResearch(uint team) => _itemResearch.TryGetValue(team, out var state) ? state : null;

    public void HandleItemResearch(MessageReader fields)
    {
        if (!ItemResearchSnapshot.TryRead(fields, out var state)) return;
        bool finished = ResearchSounds.Finished(ItemResearch(state.Team), state);
        _itemResearch[state.Team] = state;
        if (finished) ResearchFinished?.Invoke(state.Team);
        RefreshWork();
        RequirementsChanged?.Invoke();
        ProductionChanged?.Invoke();
    }

    // Research uses the same server-defined tier as its laboratory, without rechecking construction-only prerequisites.
    public string LabResearchTierBlockReason(uint team) =>
        !_buildingTierRequirements.TryGetValue(BuildingCatalog.ResearchLab, out int tier) ? Lang.T("연구 조건 수신 대기") :
        TeamTier(team).Tier < tier ? Lang.F("HQ {0}티어 완료 필요", tier) : null;

    // A laboratory runs one research at a time.
    public bool LabResearching(Building lab) => lab != null &&
        ItemResearch(lab.SideId) is { Researching: true } item && item.LabId == lab.BuildingId;
}
