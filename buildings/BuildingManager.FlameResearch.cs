using System.Collections.Generic;

public partial class BuildingManager
{
    private readonly Dictionary<uint, FlameResearchSnapshot> _flameResearch = new();
    public FlameResearchSnapshot? FlameResearch(uint team) => _flameResearch.TryGetValue(team, out var state) ? state : null;

    public void HandleFlameResearch(string[] parts)
    {
        if (!FlameResearchSnapshot.TryParse(parts, out var state)) return;
        _flameResearch[state.Team] = state;
        RefreshWork();
        RequirementsChanged?.Invoke();
        ProductionChanged?.Invoke();
    }
}
