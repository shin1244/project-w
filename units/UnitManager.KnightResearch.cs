public partial class UnitManager
{
    public string KnightResearchBlockReason(Building lab)
    {
        if (!CommanderControl || Spectating || _controlledHeroType.HasValue || !CanUseSelectedBuilding(lab) ||
            lab.BuildingType != BuildingCatalog.ResearchLab) return Lang.T("아군 기술연구소를 선택하세요");
        if (lab.IsUnderConstruction) return Lang.T("기술연구소 건설 중");
        if (Buildings.KnightResearch(lab.SideId) is not KnightResearchSnapshot state) return Lang.T("연구 정보 수신 대기");
        if (state.Unlocked) return Lang.T("연구 완료");
        if (state.Researching) return state.LabId == lab.BuildingId ? Lang.T("연구 중") : Lang.T("다른 기술연구소에서 연구 중");
        if (Buildings.LabResearching(lab)) return Lang.T("이 기술연구소는 다른 연구 중");
        if (Buildings.KnightResearchTierBlockReason(lab.SideId) is string reason) return reason;
        if (Buildings.CommanderWood < state.Wood) return Lang.T("목재 부족");
        return Buildings.CommanderOil < state.Oil ? Lang.T("기름 부족") : null;
    }

    public string ItemResearchBlockReason(Building lab)
    {
        if (!CommanderControl || Spectating || _controlledHeroType.HasValue || !CanUseSelectedBuilding(lab) ||
            lab.BuildingType != BuildingCatalog.ResearchLab) return Lang.T("아군 기술연구소를 선택하세요");
        if (lab.IsUnderConstruction) return Lang.T("기술연구소 건설 중");
        if (Buildings.ItemResearch(lab.SideId) is not ItemResearchSnapshot state) return Lang.T("연구 정보 수신 대기");
        if (state.Unlocked) return Lang.T("연구 완료");
        if (state.Researching) return state.LabId == lab.BuildingId ? Lang.T("연구 중") : Lang.T("다른 기술연구소에서 연구 중");
        if (Buildings.LabResearching(lab)) return Lang.T("이 기술연구소는 다른 연구 중");
        if (Buildings.KnightResearchTierBlockReason(lab.SideId) is string reason) return reason;
        if (Buildings.CommanderWood < state.Wood) return Lang.T("목재 부족");
        return Buildings.CommanderOil < state.Oil ? Lang.T("기름 부족") : null;
    }

    public string FlameResearchBlockReason(Building lab)
    {
        if (!CommanderControl || Spectating || _controlledHeroType.HasValue || !CanUseSelectedBuilding(lab) ||
            lab.BuildingType != BuildingCatalog.ResearchLab) return Lang.T("아군 기술연구소를 선택하세요");
        if (lab.IsUnderConstruction) return Lang.T("기술연구소 건설 중");
        if (Buildings.FlameResearch(lab.SideId) is not FlameResearchSnapshot state) return Lang.T("연구 정보 수신 대기");
        if (state.Unlocked) return Lang.T("연구 완료");
        if (state.Researching) return state.LabId == lab.BuildingId ? Lang.T("연구 중") : Lang.T("다른 기술연구소에서 연구 중");
        if (Buildings.LabResearching(lab)) return Lang.T("이 기술연구소는 다른 연구 중");
        if (Buildings.KnightResearchTierBlockReason(lab.SideId) is string reason) return reason;
        if (Buildings.CommanderWood < state.Wood) return Lang.T("목재 부족");
        return Buildings.CommanderOil < state.Oil ? Lang.T("기름 부족") : null;
    }

    public void RequestFlameBoostResearch(Building lab = null)
    {
        lab ??= Buildings?.SelectedBuilding;
        if (FlameResearchBlockReason(lab) == null)
            CommandRequested?.Invoke(Protocol.BuildFlameBoostResearch(lab.BuildingId));
    }

    public void RequestItemDiscountResearch(Building lab = null)
    {
        lab ??= Buildings?.SelectedBuilding;
        if (ItemResearchBlockReason(lab) == null)
            CommandRequested?.Invoke(Protocol.BuildItemDiscountResearch(lab.BuildingId));
    }

    public void RequestKnightResearch(Building lab = null)
    {
        lab ??= Buildings?.SelectedBuilding;
        if (KnightResearchBlockReason(lab) == null)
            CommandRequested?.Invoke(Protocol.BuildKnightResearch(lab.BuildingId));
    }
}
