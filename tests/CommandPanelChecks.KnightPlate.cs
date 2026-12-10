using Godot;
using System;
using System.Linq;

public partial class CommandPanelChecks
{
    // The forge's E research: terms and progress come from KNIGHT_PLATE, and it shares the forge with the level research.
    private void CheckKnightPlate()
    {
        const string idle = "KNIGHT_PLATE 1 0 0 0 0 43 19 27 20 1";
        const string levels = "ARMY_UPGRADE 1 5 0 15 5 0 0 0 0 0 0 0 0 0 0 0 300 120 45";
        PlayerInput input = GetNode<PlayerInput>("PlayerInput");
        var details = GetNode<SelectionDetails>("SelectionUI/SelectionDetails");
        var progress = details.FindChildren("ProductionProgress", "ProgressBar", true, false).OfType<ProgressBar>().Single();
        string plate = Lang.F("{0} 강화", UnitCatalog.Name(UnitCatalog.Knight)) + "(E)";
        Receive("BUILDING 5 9710 1 -15 14 0");
        Receive("BUILDING 5 9711 1 -12 14 0");
        Receive(levels);
        SelectBuilding(9710);
        int before = _commands.Count;
        KeyStroke(input, Key.E);
        Units.RequestKnightPlateResearch();
        Check(Caption(9) == plate && _slots[9].Disabled && _slots[9].TooltipText.Contains(Lang.T("연구 정보 수신 대기")) &&
            _commands.Count == before, "The knight plate waits for an authoritative snapshot");

        Receive(idle);
        Receive("STOCK 0 43");
        Receive("STOCK 2 18");
        KeyStroke(input, Key.E);
        Check(_slots[9].Disabled && _slots[9].TooltipText.Contains(Lang.T("기름 부족")) && _commands.Count == before,
            "Insufficient oil blocks the knight plate");
        Receive("STOCK 2 19");
        Check(!_slots[9].Disabled && Caption(9) == plate &&
            _slots[9].TooltipText.Contains(Lang.F("목재 {0:N0} · 기름 {1:N0} · {2:0.##}초", 43, 19, 27)) &&
            _slots[9].TooltipText.Contains(Lang.F("아군 {0} 최대 체력 +{1:0.##} · 방어력 +{2:0.##}", UnitCatalog.Name(UnitCatalog.Knight), 20, 1)),
            "Knight plate cost, duration and gains use arbitrary server values");

        KnightPlateSnapshot accepted = Buildings.KnightPlate(1).Value;
        foreach (string invalid in new[] {
            "KNIGHT_PLATE 0 0 0 0 0 43 19 27 20 1",
            "KNIGHT_PLATE 1 2 0 0 0 43 19 27 20 1",
            "KNIGHT_PLATE 1 0 0 1 2 43 19 27 20 1",
            "KNIGHT_PLATE 1 1 9710 1 2 43 19 27 20 1",
            "KNIGHT_PLATE 1 0 9710 3 2 43 19 27 20 1",
            "KNIGHT_PLATE 1 0 0 0 0 -1 19 27 20 1",
            "KNIGHT_PLATE 1 0 0 0 0 43 19 0 20 1",
            "KNIGHT_PLATE 1 0 0 0 0 43 19 27 NaN 1",
            "KNIGHT_PLATE 1 0 0 0 0 43 19 27 0 0",
            idle + " extra", "KNIGHT_PLATE 1 0"
        }) Receive(invalid);
        Check(Buildings.KnightPlate(1) == accepted && !_slots[9].Disabled,
            "Malformed snapshots never replace accepted knight plate terms");

        KeyStroke(input, Key.E);
        Check(_commands.Count == before + 1 && _commands[^1] == "RESEARCH_KNIGHT_PLATE 9710" && Buildings.KnightPlate(1) == accepted,
            "E sends one research command and awaits authoritative progress");
        Receive("KNIGHT_PLATE 1 0 9710 9 27 43 19 27 20 1");
        details._Process(0);
        Check(_slots[9].Disabled && Caption(9) == plate + " " + Lang.F("{0:0}초", 9) && progress.IsVisibleInTree() &&
            Math.Abs(progress.Value - 100.0 * 18 / 27) < .01, "Forge progress shows the knight plate from server seconds");
        Check(_slots[8].Disabled && _slots[8].TooltipText.Contains(Lang.T("이 조병창은 다른 연구 중")),
            "A forge busy with the knight plate cannot start health research");

        Receive("STOCK 0 1000");
        Receive("STOCK 2 1000");
        before = _commands.Count;
        SelectBuilding(9711);
        KeyStroke(input, Key.E);
        Check(_slots[9].Disabled && _slots[9].TooltipText.Contains(Lang.T("다른 비허가 실험실에서 연구 중")) && _commands.Count == before &&
            !_slots[8].Disabled, "Another forge cannot repeat the knight plate but may research health");

        Receive(idle);
        Receive("ARMY_UPGRADE 1 5 0 15 5 0 0 0 0 0 0 0 9711 1 30 45 300 120 45");
        KeyStroke(input, Key.E);
        Check(_slots[9].Disabled && _slots[9].TooltipText.Contains(Lang.T("이 비허가 실험실은 다른 연구 중")) && _commands.Count == before,
            "A forge busy with health research cannot start the knight plate");
        Receive(levels);

        Receive("KNIGHT_PLATE 2 1 0 0 0 43 19 27 20 1");
        Check(Buildings.KnightPlate(1) is { Unlocked: false } && Buildings.KnightPlate(2) is { Unlocked: true },
            "Enemy completion does not touch the local research");
        Receive("KNIGHT_PLATE 1 1 0 0 0 43 19 27 20 1");
        KeyStroke(input, Key.E);
        Check(_slots[9].Disabled && Caption(9) == plate + " " + Lang.T("완료") && _commands.Count == before,
            "A completed knight plate stays unavailable");

        Receive("REMOVE 9710");
        Receive("REMOVE 9711");
        Receive("STOCK 0 100");
        SelectBuilding(201);
    }
}
