public partial class UnitManager
{
    public string KnightPlateBlockReason(Building forge)
    {
        if (!CommanderControl || Spectating || _controlledHeroType.HasValue || !CanUseSelectedBuilding(forge) ||
            forge.BuildingType != BuildingCatalog.Forge) return Lang.T("아군 비허가 실험실을 선택하세요");
        if (forge.IsUnderConstruction) return Lang.T("비허가 실험실 건설 중");
        if (Buildings.KnightPlate(forge.SideId) is not KnightPlateSnapshot state) return Lang.T("연구 정보 수신 대기");
        if (state.Unlocked) return Lang.T("연구 완료");
        if (state.Researching) return state.ForgeId == forge.BuildingId ? Lang.T("연구 중") : Lang.T("다른 비허가 실험실에서 연구 중");
        if (Buildings.ForgeBusy(forge)) return Lang.T("이 비허가 실험실은 다른 연구 중");
        if (Buildings.CommanderWood < state.Wood) return Lang.T("목재 부족");
        return Buildings.CommanderOil < state.Oil ? Lang.T("기름 부족") : null;
    }

    public void RequestKnightPlateResearch(Building forge = null)
    {
        forge ??= Buildings?.SelectedBuilding;
        if (KnightPlateBlockReason(forge) == null)
            CommandRequested?.Invoke(Protocol.BuildKnightPlateResearch(forge.BuildingId));
    }
}
