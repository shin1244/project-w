public partial class BuildingManager
{
    public RoadDefinition? RoadTerms { get; private set; }

    public void HandleRoadDefinition(string[] parts)
    {
        if (!RoadDefinition.TryParse(parts, out var definition)) return;
        RoadTerms = definition;
        RequirementsChanged?.Invoke();
    }
}
