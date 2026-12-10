using System.Collections.Generic;

public partial class BuildingManager
{
    private readonly Dictionary<uint, TrainingDefinition> _trainingDefinitions = new();
    private readonly Dictionary<uint, TrainingTime> _trainingTimes = new();
    private readonly Dictionary<uint, BuildingDefinition> _buildingDefinitions = new();
    public TrainingDefinition? TrainingTerms(uint type) => _trainingDefinitions.TryGetValue(type, out var terms) ? terms : null;
    // The server's current time for units that slow down with headcount (TRAIN_TIME); null until it arrives.
    public TrainingTime? TrainingTimeNow(uint type) => _trainingTimes.TryGetValue(type, out var time) ? time : null;
    public BuildingDefinition? BuildingTerms(uint type) => _buildingDefinitions.TryGetValue(type, out var terms) ? terms : null;

    public void HandleTrainingDefinition(string[] parts)
    {
        if (!TrainingDefinition.TryParse(parts, out var definition)) return;
        _trainingDefinitions[definition.UnitType] = definition;
        RequirementsChanged?.Invoke();
    }

    public void HandleTrainingTime(string[] parts)
    {
        if (!TrainingTime.TryParse(parts, out var time) || _trainingTimes.TryGetValue(time.UnitType, out var known) && known == time) return;
        _trainingTimes[time.UnitType] = time;
        RequirementsChanged?.Invoke();
    }

    public void HandleBuildingDefinition(string[] parts)
    {
        if (!BuildingDefinition.TryParse(parts, out var definition)) return;
        _buildingDefinitions[definition.BuildingType] = definition;
        RequirementsChanged?.Invoke();
    }

    public string TrainingTermsBlockReason(Building producer, uint type)
    {
        if (TrainingTerms(type) is not TrainingDefinition terms)
            return UnitCatalog.IsWorkshopUnit(type) || type == UnitCatalog.Medic ? Lang.T("생산 정보 수신 대기") : null;
        if (producer == null || producer.BuildingType != terms.BuildingType) return Lang.T("생산 건물 불일치");
        if (CommanderWood < terms.Wood) return Lang.T("목재 부족");
        return CommanderOil < terms.Oil ? Lang.T("기름 부족") : null;
    }
}
