using Godot;
using System;
using System.Linq;

public partial class CommandPanelChecks
{
    // The research lab's W research: terms and progress come from ITEM_RESEARCH, and a lab runs one research at a time.
    private void CheckItemResearch()
    {
        const string idle = "ITEM_RESEARCH 1 0 0 0 0 41 17 12.5 15";
        const string complete = "ITEM_RESEARCH 1 1 0 0 0 41 17 12.5 15";
        PlayerInput input = GetNode<PlayerInput>("PlayerInput");
        var details = GetNode<SelectionDetails>("SelectionUI/SelectionDetails");
        var progress = details.FindChildren("ProductionProgress", "ProgressBar", true, false).OfType<ProgressBar>().Single();
        Receive("BUILDING 9 9700 1 -15 14 0");
        Receive("BUILDING 9 9701 1 -12 14 0");
        Receive("TEAM_TIER 1 2 201 0 0 0");
        Receive("KNIGHT_RESEARCH 1 0 0 0 0 37 11 13.5 7.25 3.5 8.5");
        SelectBuilding(9700);
        int before = _commands.Count;
        KeyStroke(input, Key.W);
        Units.RequestItemDiscountResearch();
        Check(_slots[8].Disabled && _slots[8].TooltipText.Contains(Lang.T("연구 정보 수신 대기")) && _commands.Count == before,
            "The item discount waits for an authoritative snapshot");

        Receive(idle);
        Receive("STOCK 0 41");
        Receive("STOCK 2 16");
        KeyStroke(input, Key.W);
        Check(_slots[8].Disabled && _slots[8].TooltipText.Contains(Lang.T("기름 부족")) && _commands.Count == before,
            "Insufficient oil blocks the item discount");
        Receive("STOCK 2 17");
        Check(!_slots[8].Disabled && Caption(8) == Cap("아이템 할인", "W") &&
            _slots[8].TooltipText.Contains(Lang.F("목재 {0:N0} · 기름 {1:N0} · {2:0.##}초", 41, 17, 12.5)) &&
            _slots[8].TooltipText.Contains(Lang.F("우리 팀 영웅의 아이템 가격 {0}% 할인", 15)),
            "Item discount cost, duration and percent use arbitrary server values");

        ItemResearchSnapshot accepted = Buildings.ItemResearch(1).Value;
        foreach (string invalid in new[] {
            "ITEM_RESEARCH 0 0 0 0 0 41 17 12.5 15",
            "ITEM_RESEARCH 1 2 0 0 0 41 17 12.5 15",
            "ITEM_RESEARCH 1 0 0 1 2 41 17 12.5 15",
            "ITEM_RESEARCH 1 1 9700 1 2 41 17 12.5 15",
            "ITEM_RESEARCH 1 0 9700 3 2 41 17 12.5 15",
            "ITEM_RESEARCH 1 0 0 0 0 -1 17 12.5 15",
            "ITEM_RESEARCH 1 0 0 0 0 41 17 NaN 15",
            "ITEM_RESEARCH 1 0 0 0 0 41 17 12.5 0",
            "ITEM_RESEARCH 1 0 0 0 0 41 17 12.5 100",
            idle + " extra", "ITEM_RESEARCH 1 0"
        }) Receive(invalid);
        Check(Buildings.ItemResearch(1) == accepted && !_slots[8].Disabled,
            "Malformed snapshots never replace accepted item research terms");

        KeyStroke(input, Key.W);
        Check(_commands.Count == before + 1 && _commands[^1] == "RESEARCH_ITEM_DISCOUNT 9700" &&
            Buildings.ItemResearch(1) == accepted && Buildings.CommanderWood == 41 && Buildings.CommanderOil == 17,
            "W sends one research command and awaits authoritative spending and progress");
        Receive("ITEM_RESEARCH 1 0 9700 5 12.5 41 17 12.5 15");
        details._Process(0);
        Check(_slots[8].Disabled && progress.IsVisibleInTree() && Math.Abs(progress.Value - 100 * (1 - 5 / 12.5)) < .01,
            "Laboratory progress shows the item research from server durations");
        Check(_slots[7].Disabled && _slots[7].TooltipText.Contains(Lang.T("이 기술연구소는 다른 연구 중")),
            "A laboratory busy with the item discount cannot start the wire charge");
        before = _commands.Count;
        SelectBuilding(9701);
        KeyStroke(input, Key.W);
        Check(_slots[8].Disabled && _slots[8].TooltipText.Contains(Lang.T("다른 기술연구소에서 연구 중")) && _commands.Count == before &&
            !_slots[7].Disabled, "Another laboratory cannot repeat the item discount but may research the wire charge");

        Receive("ITEM_RESEARCH 2 1 0 0 0 41 17 12.5 15");
        Check(Buildings.ItemResearch(1) is { Researching: true } && Buildings.ItemResearch(2) is { Unlocked: true },
            "Enemy completion does not touch the local research");
        Receive(complete);
        Check(_slots[8].Disabled && Caption(8) == Cap("아이템 할인", "W") + " " + Lang.T("완료") && _commands.Count == before,
            "Completed item discount stays unavailable");

        Receive("REMOVE 9700");
        Receive("REMOVE 9701");
        Receive("TEAM_TIER 1 1 201 0 0 0");
        SelectBuilding(201);
    }
}
