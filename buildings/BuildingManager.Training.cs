using System.Collections.Generic;

public partial class BuildingManager
{
    private readonly Dictionary<uint, TrainingDefinition> _trainingDefinitions = new();
    private readonly Dictionary<uint, TrainingTime> _trainingTimes = new();
    private readonly Dictionary<uint, BuildingDefinition> _buildingDefinitions = new();
    public TrainingDefinition? TrainingTerms(uint type) => _trainingDefinitions.TryGetValue(type, out var terms) ? terms : null;
    // The server's current time for units that slow down with the commander's crews (TRAIN_TIME); null until it arrives.
    public TrainingTime? TrainingTimeNow(uint type) => _trainingTimes.TryGetValue(type, out var time) ? time : null;
    // The server's current wood price for a unit whose price grows with the commander's crews; null until TRAIN_TIME arrives.
    public long? TrainingWoodNow(uint type) =>
        TrainingTerms(type) is TrainingDefinition { PerCrewWood: > 0 } && TrainingTimeNow(type) is TrainingTime now ? now.Wood : null;
    public BuildingDefinition? BuildingTerms(uint type) => _buildingDefinitions.TryGetValue(type, out var terms) ? terms : null;

    public void HandleTrainingDefinition(MessageReader fields)
    {
        if (!TrainingDefinition.TryRead(fields, out var definition)) return;
        _trainingDefinitions[definition.UnitType] = definition;
        RequirementsChanged?.Invoke();
    }

    public void HandleTrainingTime(MessageReader fields)
    {
        if (!TrainingTime.TryRead(fields, out var time) || _trainingTimes.TryGetValue(time.UnitType, out var known) && known == time) return;
        _trainingTimes[time.UnitType] = time;
        RequirementsChanged?.Invoke();
    }

    public void HandleBuildingDefinition(MessageReader fields)
    {
        if (!BuildingDefinition.TryRead(fields, out var definition)) return;
        _buildingDefinitions[definition.BuildingType] = definition;
        RequirementsChanged?.Invoke();
    }

    public string TrainingTermsBlockReason(Building producer, uint type)
    {
        if (TrainingTerms(type) is not TrainingDefinition terms)
            return UnitCatalog.IsWorkshopUnit(type) || type == UnitCatalog.Ash ? Lang.T("생산 정보 수신 대기") : null;
        if (producer == null || producer.BuildingType != terms.BuildingType) return Lang.T("생산 건물 불일치");
        if (CommanderWood < (TrainingWoodNow(type) ?? terms.Wood)) return Lang.T("목재 부족");
        return CommanderOil < terms.Oil ? Lang.T("기름 부족") : null;
    }
}
