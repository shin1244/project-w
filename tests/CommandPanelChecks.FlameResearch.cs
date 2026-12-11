using Godot;
using System;
using System.Linq;

public partial class CommandPanelChecks
{
    // The research lab's E research: terms and progress come from FLAME_RESEARCH, and a lab runs one research at a time.
    private void CheckFlameResearch()
    {
        const string idle = "FLAME_RESEARCH 1 0 0 0 0 47 23 14.5 35";
        const string complete = "FLAME_RESEARCH 1 1 0 0 0 47 23 14.5 35";
        PlayerInput input = GetNode<PlayerInput>("PlayerInput");
        var details = GetNode<SelectionDetails>("SelectionUI/SelectionDetails");
        var progress = details.FindChildren("ProductionProgress", "ProgressBar", true, false).OfType<ProgressBar>().Single();
        string boost = Lang.F("{0} 가속", UnitCatalog.Name(UnitCatalog.FlameAutomaton)) + "(E)";
        Receive("BUILDING 9 9720 1 -15 14 0");
        Receive("BUILDING 9 9721 1 -12 14 0");
        Receive("TEAM_TIER 1 2 201 0 0 0");
        Receive("KNIGHT_RESEARCH 1 0 0 0 0 37 11 13.5 7.25 3.5 8.5");
        Receive("ITEM_RESEARCH 1 0 0 0 0 41 17 12.5 15");
        SelectBuilding(9720);
        int before = _commands.Count;
        KeyStroke(input, Key.E);
        Units.RequestFlameBoostResearch();
        Check(Caption(9) == boost && _slots[9].Disabled && _slots[9].TooltipText.Contains(Lang.T("연구 정보 수신 대기")) &&
            _commands.Count == before, "The flame boost waits for an authoritative snapshot");

        Receive(idle);
        Receive("STOCK 0 47");
        Receive("STOCK 2 22");
        KeyStroke(input, Key.E);
        Check(_slots[9].Disabled && _slots[9].TooltipText.Contains(Lang.T("기름 부족")) && _commands.Count == before,
            "Insufficient oil blocks the flame boost");
        Receive("STOCK 2 23");
        Check(!_slots[9].Disabled && Caption(9) == boost &&
            _slots[9].TooltipText.Contains(Lang.F("목재 {0:N0} · 기름 {1:N0} · {2:0.##}초", 47, 23, 14.5)) &&
            _slots[9].TooltipText.Contains(Lang.F("아군 {0} 이동 속도 +{1}%", UnitCatalog.Name(UnitCatalog.FlameAutomaton), 35)),
            "Flame boost cost, duration and speed use arbitrary server values");

        FlameResearchSnapshot accepted = Buildings.FlameResearch(1).Value;
        foreach (string invalid in new[] {
            "FLAME_RESEARCH 0 0 0 0 0 47 23 14.5 35",
            "FLAME_RESEARCH 1 2 0 0 0 47 23 14.5 35",
            "FLAME_RESEARCH 1 0 0 1 2 47 23 14.5 35",
            "FLAME_RESEARCH 1 1 9720 1 2 47 23 14.5 35",
            "FLAME_RESEARCH 1 0 9720 3 2 47 23 14.5 35",
            "FLAME_RESEARCH 1 0 0 0 0 -1 23 14.5 35",
            "FLAME_RESEARCH 1 0 0 0 0 47 23 NaN 35",
            "FLAME_RESEARCH 1 0 0 0 0 47 23 14.5 0",
            idle + " extra", "FLAME_RESEARCH 1 0"
        }) Receive(invalid);
        Check(Buildings.FlameResearch(1) == accepted && !_slots[9].Disabled,
            "Malformed snapshots never replace accepted flame boost terms");

        KeyStroke(input, Key.E);
        Check(_commands.Count == before + 1 && _commands[^1] == "RESEARCH_FLAME_BOOST 9720" &&
            Buildings.FlameResearch(1) == accepted && Buildings.CommanderWood == 47 && Buildings.CommanderOil == 23,
            "E sends one research command and awaits authoritative spending and progress");
        Receive("FLAME_RESEARCH 1 0 9720 5 14.5 47 23 14.5 35");
        details._Process(0);
        Check(_slots[9].Disabled && progress.IsVisibleInTree() && Math.Abs(progress.Value - 100 * (1 - 5 / 14.5)) < .01,
            "Laboratory progress shows the flame boost from server durations");
        Check(_slots[7].Disabled && _slots[7].TooltipText.Contains(Lang.T("이 기술연구소는 다른 연구 중")) &&
            _slots[8].Disabled && _slots[8].TooltipText.Contains(Lang.T("이 기술연구소는 다른 연구 중")),
            "A laboratory busy with the flame boost cannot start another research");
        before = _commands.Count;
        SelectBuilding(9721);
        KeyStroke(input, Key.E);
        Check(_slots[9].Disabled && _slots[9].TooltipText.Contains(Lang.T("다른 기술연구소에서 연구 중")) && _commands.Count == before &&
            !_slots[7].Disabled, "Another laboratory cannot repeat the flame boost but may research the wire charge");

        Receive("FLAME_RESEARCH 2 1 0 0 0 47 23 14.5 35");
        Check(Buildings.FlameResearch(1) is { Researching: true } && Buildings.FlameResearch(2) is { Unlocked: true },
            "Enemy completion does not touch the local research");
        Receive(complete);
        Check(_slots[9].Disabled && Caption(9) == boost + " " + Lang.T("완료") && _commands.Count == before,
            "Completed flame boost stays unavailable");

        Receive("REMOVE 9720");
        Receive("REMOVE 9721");
        Receive("TEAM_TIER 1 1 201 0 0 0");
        SelectBuilding(201);
    }
}
