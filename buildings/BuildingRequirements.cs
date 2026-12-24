using System;
using System.Collections.Generic;

public partial class BuildingManager
{
    // 접속 시 받은 정의만 보관하고, 충족 여부는 현재 아군 건물에서 매번 계산합니다.
    private readonly Dictionary<uint, uint[]> _unitRequirements = new();
    private readonly Dictionary<uint, uint[]> _buildingRequirements = new();
    private readonly Dictionary<uint, int> _buildingTierRequirements = new();
    public event Action RequirementsChanged;

    // REQUIRES UNIT|BUILDING type [선행 건물 타입...]
    public void HandleRequirements(MessageReader fields)
    {
        var definitions = fields.Word(2) == 0 ? _unitRequirements : _buildingRequirements;
        uint type = fields.UInt();
        var required = new uint[fields.Entries()];
        for (int i = 0; i < required.Length; i++) required[i] = fields.UInt();
        if (!fields.Done) return;
        definitions[type] = required;
        RequirementsChanged?.Invoke();
    }

    public string UnitRequirementBlockReason(uint type) => RequirementBlockReason(_unitRequirements, type);
    // REQUIRES_TIER BUILDING type tier
    public void HandleTierRequirements(MessageReader fields)
    {
        bool building = fields.Word(2) == 1;
        uint type = fields.UInt();
        int tier = fields.Count();
        if (!fields.Done || !building || !BuildingCatalog.IsPlayerBuildable(type) || tier is < 1 or > 3) return;
        _buildingTierRequirements[type] = tier;
        RequirementsChanged?.Invoke();
    }

    public string BuildingRequirementBlockReason(uint type)
    {
        if (_buildingTierRequirements.TryGetValue(type, out int tier))
        {
            if (_localTeam == 0 || TeamTier(_localTeam).Tier < tier) return Lang.F("HQ {0}티어 완료 필요", tier);
        }
        else if (BuildingCatalog.IsTierTwo(type))
            return Lang.T("건설 조건 수신 대기");
        return RequirementBlockReason(_buildingRequirements, type);
    }

    private string RequirementBlockReason(Dictionary<uint, uint[]> definitions, uint type)
    {
        if (!definitions.TryGetValue(type, out uint[] required)) return null;
        List<string> missing = null;
        foreach (uint prerequisite in required)
        {
            bool complete = false;
            foreach (Building building in _buildings.Values)
                if (_localTeam != 0 && building.SideId == _localTeam && building.BuildingType == prerequisite &&
                    !building.IsUnderConstruction && !building.IsQueuedForDeletion())
                {
                    complete = true;
                    break;
                }
            if (!complete) (missing ??= new()).Add(BuildingCatalog.Name(prerequisite));
        }
        return missing == null ? null : Lang.F("선행 건물 필요: {0} (완공)", string.Join(", ", missing));
    }
}
