using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

// 실제 Main 씬에 서버 스냅샷만 주입해 선택에 따른 표시를 확인합니다. 서버에는 연결하지 않습니다.
public partial class CommandPanelChecks : Main
{
    private static readonly BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly Dictionary<int, Button> _slots = new();
    private readonly List<string> _commands = new();
    private MemoryStream _wire;

    public override async void _Ready()
    {
        try
        {
            var net = GetNode<NetClient>("/root/Net");
            typeof(Main).GetField("_net", PrivateInstance).SetValue(this, net);
            using var wire = new MemoryStream();
            _wire = wire;
            using var writer = new StreamWriter(wire, new UTF8Encoding(false)) { AutoFlush = true };
            typeof(NetClient).GetField("_writer", PrivateInstance).SetValue(net, writer);
            InvokeMain("ConnectInput");
            Fog.Configure(Map);
            Check(Map.HasMap && Map.SyncError == null, "The real Main scene loads its map");
            Check(Commands == GetNode<CommandPanel>("SelectionUI/CommandPanel") && Commands.Units == Units &&
                Commands.Buildings == Buildings, "Main wires the command panel to the live selection managers");
            Check(GetNode<PlayerInput>("PlayerInput").Commands == Commands,
                "PlayerInput routes construction hotkeys through the command panel");
            Units.CommandRequested += _commands.Add;
            Units.CommandRequested += command => InvokeMain("SendCommand", command);
            for (int number = 1; number <= 12; number++)
                _slots.Add(number, Commands.GetNode<Button>($"Slots/Slot{number}"));
            Check(Commands.GetNode<GridContainer>("Slots").Columns == 4 && Commands.GetNode("Slots").GetChildCount() == 12,
                "The panel holds twelve slots in rows of four");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Expect("No selection leaves every slot empty");
            CheckNoCrewTrain("No player identity or selection cannot request a worker");

            BeginSession(7, 1);
            Receive("SIGHT UNIT 0 8");
            Receive("SIGHT UNIT 1 8");
            Receive("SIGHT UNIT 100 8");
            Receive("SIGHT BUILDING 0 12");
            Receive("UNIT 0 101 7 -10 0 1");
            Receive("UNIT 1 102 7 -7 0 1");
            Receive("SIEGE_STATE 102 MOBILE 0 0"); // 램머는 현장 모드가 있어 서버 모드 상태를 받아야 전환 칸이 켜집니다.
            Receive("UNIT 100 103 0 -4 0 1");
            Receive("UNIT 2 104 9 -1 0 1");
            Receive("UNIT 1 105 8 2 0 2");
            Receive("BUILDING 0 201 1 -10 8 0");
            Receive("BUILDING 1 202 1 -4 8 0");
            Receive("BUILDING 0 203 2 10 8 0");
            Receive("BUILDING_VISION 203 1");

            SelectUnit(101);
            ExpectUnit("An owned worker shows attack, stop, hold and build on their key cells");
            CheckTierMenu();
            CheckRequirements();
            CheckTierConstructionRequirements();
            CheckCombatCommands();
            SelectUnit(102);
            ExpectUnit("An owned combat unit shows the same three commands, plus deploy for site-mode heavies");
            InvokeMain("SelectBox", GetViewport().GetVisibleRect());
            Check(Units.SelectedUnitIds.Count == 2, "Box selection selects only the two owned units");
            ExpectUnit("Multiple owned units retain the unit command layout");

            foreach (uint id in new uint[] { 103, 104, 105 })
            {
                SelectUnit(101);
                SelectUnit(id);
                Expect($"Non-controllable unit {id} clears the prior unit command layout");
                CheckNoCrewTrain("Non-controllable units cannot request workers");
            }

            SelectBuilding(201);
            Expect("The friendly town hall shows worker", (7, Cap("크루", "Q")));
            Check(Cell(7) == 0 && Cell(1) == 8 && Cell(3) == 11,
                "The town hall's worker takes the top row, Z upgrade its Z cell and Esc cancel the free bottom-right cell");
            Check(Units.SelectedUnitIds.Count == 0, "Building selection clears selected units");
            Receive("STOCK 0 100");
            CheckCrewTrain();
            CheckCrewTime();
            CheckTownHallTiers();
            CheckForgeResearch();
            await CheckBarracksProduction();
            await CheckCancellation();
            CheckWorkshopUnits();
            await CheckWorkshopTooltipAfterLoss();
            CheckItemResearch();
            CheckRammerPlate();
            foreach (uint id in new uint[] { 202, 203 })
            {
                SelectBuilding(201);
                SelectBuilding(id);
                Expect($"Building {id} has no available commands");
                CheckNoCrewTrain("Towers and enemy halls cannot request workers");
            }
            SelectBuilding(201);
            SelectUnit(101);
            Check(Buildings.SelectedBuilding == null, "Unit selection clears the selected building");
            ExpectUnit("Switching directly from a hall to a unit replaces its commands");
            CheckNoCrewTrain("Unit selection cannot retain the hall action");
            InvokeMain("ClearSelection");
            Expect("Clearing selection returns the commander to the production panel");
            CheckCommanderBoard();

            SelectUnit(101);
            Receive("UNIT 0 101 9 -10 0 1");
            Expect("Changing a selected unit's owner clears its commands immediately");
            SelectUnit(102);
            Receive("REMOVE 102");
            Expect("Removing a selected unit clears its commands during the death animation");
            Receive("UNIT 0 101 7 -10 0 1");
            SelectUnit(101);
            Receive("HIDE 101");
            Expect("Hiding a selected unit clears its commands immediately");
            SelectBuilding(201);
            Receive("BUILDING 0 201 2 -10 8 0");
            Expect("Changing the selected hall's team clears worker immediately");
            CheckNoCrewTrain("Changing the hall's team prevents worker requests");
            Receive("BUILDING 0 201 1 -10 8 0");
            Expect("A selected hall returning to our team restores worker", (7, Cap("크루", "Q")));
            Receive("REMOVE 201");
            Expect("Removing the selected hall clears worker");
            CheckNoCrewTrain("Removed halls cannot request workers");

            SelectBuilding(203);
            Receive("WELCOME 8 2 COMMANDER");
            Expect("Changing the local team refreshes an already selected hall", (7, Cap("크루", "Q")));
            CheckCrewTrain();
            Receive("TEAM_TIER 2 1 203 0 0 0 37 11 13");
            Receive("STOCK 0 37");
            Receive("STOCK 2 11");
            Check(!_slots[1].Disabled, "The new commander can use freshly received upgrade terms and both resources");
            Map.StopSync();
            long sentBeforeSyncGate = _wire.Length;
            _slots[7].EmitSignal(BaseButton.SignalName.Pressed);
            Check(_wire.Length == sentBeforeSyncGate, "Main blocks training transmission before world synchronization");
            Buildings.HandleRequirements("REQUIRES UNIT 0 5".Split(' '));
            Receive($"MAP 2 {Map.MapHash}");
            Expect("A new map synchronization clears the previous selection");
            Check(Buildings.UnitRequirementBlockReason(0) == null, "New sessions discard old requirement definitions");
            Check(Buildings.TrainingTerms(UnitCatalog.PourCannon) == null,
                "Map synchronization discards production costs");
            Check(Buildings.ItemResearch(1) == null && Buildings.ItemResearch(2) == null &&
                Buildings.RammerPlate(1) == null && Buildings.RammerPlate(2) == null,
                "Map synchronization discards both teams' lab and forge research unlocks, progress and costs");
            Receive("TEAM_TIER 2 3 203 0 0 0");
            Check(Buildings.BuildingRequirementBlockReason(BuildingCatalog.Workshop) == Lang.T("건설 조건 수신 대기") &&
                Buildings.BuildingRequirementBlockReason(BuildingCatalog.ResearchLab) == Lang.T("건설 조건 수신 대기"),
                "Map synchronization discards tier definitions even if a new team tier has already arrived");
            Buildings.ResetTeamTiers();
            Check(Buildings.CommanderWood == 0 && Buildings.CommanderOil == 0 && !Buildings.TeamTier(2).HasUpgradeTerms,
                "Map resynchronization clears upgrade terms and both commander resource balances");
            Receive("WORLD_READY");
            CheckNoCrewTrain("A new session cannot reuse the old player identity");
            Receive("WELCOME 8 2 COMMANDER");
            Receive("BUILDING 0 204 2 10 8 0");
            SelectBuilding(204);
            CheckCrewTrain();
            Receive("STOCK 0 37");
            Receive("TEAM_TIER 2 1 204 0 0 0 37 11 13");
            int upgradeBeforeReconnect = _commands.Count;
            Units.RequestUpgradeTownHall();
            Check(_slots[1].Disabled && _commands.Count == upgradeBeforeReconnect,
                "Reconnect cannot reuse the previous oil balance before a fresh STOCK response");
            Receive("STOCK 2 11");
            KeyStroke(GetNode<PlayerInput>("PlayerInput"), Key.Z);
            Check(_commands.Count == upgradeBeforeReconnect + 1 && _commands[^1] == "UPGRADE_TOWNHALL 204",
                "Fresh reconnect snapshots enable upgrading only the new hall");
            int unitsBeforeResponse = Units.LiveUnits.Count;
            Receive("UNIT 0 301 8 0 0 2");
            Check(Units.LiveUnits.Count == unitsBeforeResponse + 1,
                "The server UNIT response creates the worker");
            SelectUnit(301);
            ExpectUnit("Selection works after reconnecting as a different player");
            _slots[2].EmitSignal(BaseButton.SignalName.Pressed);
            Check(Commands.IsBuildMenuOpen, "A reconnected worker can reopen the tier-two menu");
            Receive("REQUIRES_TIER BUILDING 8 2");
            Receive("REQUIRES_TIER BUILDING 9 2");
            Check(_slots[4].Disabled && _slots[5].Disabled, "Fresh definitions cannot reuse the previous session's unlocked tier");
            Receive("TEAM_TIER 2 2 204 0 0 0");
            Check(!_slots[4].Disabled && !_slots[5].Disabled, "Reconnect unlocks construction after fresh definitions and team state");
            InvokeMain("OnConnectionClosed", "Command panel test disconnect");
            Expect("Disconnect clears the visible commands");
            Check(!Commands.IsBuildMenuOpen, "Disconnect exits the tier-two menu");
            Check(Buildings.CommanderWood == 0 && Buildings.CommanderOil == 0 && !Buildings.TeamTier(2).HasUpgradeTerms,
                "Disconnect clears upgrade terms and balances");
            CheckNoCrewTrain("Disconnect prevents requests using stale identity or hall selection");
            CheckBuildingWork();
            CheckPumpStaff();

            GD.Print("PASS: production/construction commands, cancellation ownership, server-defined town hall wood/oil terms, insufficient-resource gates, legacy snapshots, progress, removal, reconnect, production/research building motion and pump staff");
            GetTree().Quit();
        }
        catch (Exception error) { GD.PushError(error.ToString()); GetTree().Quit(1); }
    }

    private void ExpectUnit(string message)
    {
        if (Units.TryGetSelectedCrew(out _))
            Expect(message, (1, Cap("1티어 건설", "Z")), (2, Cap("2티어 건설", "X")),
                (4, Cap("공격", "A")), (5, Cap("정지", "S")), (6, Cap("홀드", "D")),
                (11, Cap("쉬는 크루 채집", "`")), (12, Cap("작업 취소", "V")));
        else if (Units.LiveUnits.Any(unit => Units.SelectedUnitIds.Contains(unit.UnitId) && UnitCatalog.HasSiteMode(unit.UnitType)))
            Expect(message, (1, Cap("공성 전개", "Z")), (4, Cap("공격", "A")), (5, Cap("정지", "S")), (6, Cap("홀드", "D")));
        else Expect(message, (4, Cap("공격", "A")), (5, Cap("정지", "S")), (6, Cap("홀드", "D")));
    }

    private void CheckRequirements()
    {
        // 임의의 서버 정의를 사용해 클라이언트에 기술 의존성이 하드코딩되지 않았는지 확인합니다.
        Receive("REQUIRES UNIT 1 4 5");
        Receive("REQUIRES BUILDING 5 4");
        Receive("REQUIRES BUILDING 6 5");
        Receive("BUILDING 4 901 1 -12 12 0");
        Receive("BUILDING 5 902 2 12 12 0");
        Receive("BUILDING 5 903 1 0 12 0");
        Receive("CONSTRUCTION 903 99");
        SelectBuilding(901);
        int sent = _commands.Count;
        _slots[7].EmitSignal(BaseButton.SignalName.Pressed);
        Units.RequestTrain(UnitCatalog.Rammer);
        Check(_slots[7].Disabled && !_slots[8].Disabled && _slots[7].TooltipText.Contains(Lang.T("비허가 실험실")) &&
            _commands.Count == sent, "Enemy and incomplete prerequisites do not unlock training or direct commands");
        Receive("CONSTRUCTION 903 100");
        Check(!_slots[7].Disabled, "Completion immediately refreshes the selected producer");
        _slots[7].EmitSignal(BaseButton.SignalName.Pressed);
        Check(_commands.Count == sent + 1 && _commands[^1] == "TRAIN 901 1", "Unlocked training uses the normal request path");
        Receive("QUEUE 901 40 9901:1:7:1");
        Receive("REMOVE 903");
        Check(_slots[7].Disabled && Buildings.SelectedBuilding.ProductionQueue.Count == 1,
            "Destroying a prerequisite locks new training without removing already queued work");
        Receive("REQUIRES UNIT 1 4 invalid");
        Check(_slots[7].Disabled, "Malformed requirements cannot partially replace a valid definition");
        Receive("REQUIRES UNIT 1");
        Check(!_slots[7].Disabled, "An explicit empty requirement list restores training");
        Receive("REMOVE 901");
        Receive("REMOVE 902");

        SelectUnit(101);
        Placement.Cancel();
        _slots[1].EmitSignal(BaseButton.SignalName.Pressed);
        Check(_slots[5].Disabled && _slots[10].Disabled && !_slots[4].Disabled,
            "The build menu derives each lock from its own server requirements");
        KeyStroke(GetNode<PlayerInput>("PlayerInput"), Key.S);
        _slots[5].EmitSignal(BaseButton.SignalName.Pressed);
        Check(Commands.IsBuildMenuOpen && !Placement.Active, "Locked buttons and hotkeys leave the build menu open");
        Receive("BUILDING 4 904 2 0 12 0");
        Check(_slots[5].Disabled, "Enemy prerequisites do not unlock construction");
        Receive("BUILDING 4 904 1 0 12 0");
        Receive("CONSTRUCTION 904 0");
        Check(_slots[5].Disabled, "Construction sites do not count as complete prerequisites");
        Receive("CONSTRUCTION 904 100");
        Check(!_slots[5].Disabled && Commands.IsBuildMenuOpen, "Completion unlocks the existing open menu");
        Receive("BUILDING 4 905 1 8 12 0");
        Receive("REMOVE 904");
        Check(!_slots[5].Disabled, "One remaining completed friendly prerequisite is sufficient");
        Receive("BUILDING 4 905 2 8 12 0");
        Check(_slots[5].Disabled, "Changing the last prerequisite's team immediately relocks construction");
        Receive("REMOVE 905");
        Receive("REQUIRES BUILDING 5");
        Receive("REQUIRES BUILDING 6");
        Commands.CancelMenu();
    }

    private void Expect(string message, params (int Slot, string Text)[] entries)
    {
        // 아무것도 고르지 않은 지휘관은 빈 패널 대신 생산 패널(생산·건설·쉬는 크루 채집·작업 취소)을 봅니다.
        if (entries.Length == 0 && CommanderIdle && Commands.ProductionView) entries = PageEntries(Commands.Page);
        var expected = entries.ToDictionary(entry => entry.Slot, entry => entry.Text);
        bool townHall = !Commands.ProductionView && expected.GetValueOrDefault(7) == Cap("크루", "Q");
        if (townHall) expected[1] = Lang.F("{0}티어 업그레이드", 2) + "(Z)";
        foreach ((int number, Button button) in _slots)
        {
            string text = expected.GetValueOrDefault(number, "");
            // 생산 패널 칸은 우리 건물 전체의 대기 수를 상태로 붙입니다.
            if (UnitsPage && text.Length > 0 && ProductionUnit(number) is uint queuedUnit && Units.PanelQueued(queuedUnit) is int queued and > 0)
                text += " " + Lang.F("대기 {0}", queued);
            bool disabled = text.Length == 0 || (townHall && number == 1) ||
                (UnitsPage && ProductionUnit(number) is uint unit && Units.PanelTrainBlockReason(unit, Units.PanelProducer(unit)) != null) ||
                (Commands.ProductionView && Commands.Page == CommandPanel.ProductionPage.Upgrades && button.Disabled) ||
                ((Commands.IsBuildMenuOpen || BuildPage) && MenuBuilding(text) is uint type && Buildings.BuildingRequirementBlockReason(type) != null);
            Check(Caption(number) == text && button.Disabled == disabled && ((CommandSlot)button).CommandName.Length == 0 == (text.Length == 0),
                $"{message}: slot {number} expected '{text}', got '{Caption(number)}' (disabled={button.Disabled})");
        }
        ExpectKeyCells(message);
    }

    // 아무것도 고르지 않은 지휘관의 생산 패널: Q~D는 대기열이 가장 짧은 건물에서 생산, F는 GATHER_IDLE, V는 작업 취소 도구,
    // Z는 크루 없는 건설 메뉴. TAB은 명령 패널과 오가고, 유닛을 고르면 명령 패널, 선택을 풀면 생산 패널로 돌아갑니다.
    private void CheckCommanderBoard()
    {
        Check(CommanderIdle && Commands.ProductionView, "The cleared commander is on the production panel");
        Expect("A commander with nothing selected sees the production panel", CommanderBoard);
        int sent = _commands.Count;
        Building hall = Units.PanelProducer(UnitCatalog.Crew);
        Check(hall?.BuildingId == 201, "The panel trains workers at the friendly hall");
        _slots[7].EmitSignal(BaseButton.SignalName.Pressed);
        Check(_commands.Count == sent + 1 && _commands[^1] == Protocol.BuildTrain(201, UnitCatalog.Crew),
            "Q on the production panel trains a worker without selecting the hall");
        sent = _commands.Count;
        _slots[11].EmitSignal(BaseButton.SignalName.Pressed);
        Check(_commands.Count == sent, "F1 has no idle-worker cell: ` sends idle workers from any panel");
        CheckProductionPages();

        // 우클릭: 지형은 병력 공용 랠리, Ctrl(크루)은 우리 HQ마다 RALLY. 서버 ARMY_RALLY가 오면 흰 선을 긋습니다.
        Check(Units.RequestProductionRally(null, new Vector3(3, 0, -4), false) && _commands[^1] == Protocol.BuildArmyRally(3, -4),
            "A production-panel right-click on the ground sets the shared army rally");
        Check(Units.RequestProductionRally(null, new Vector3(3, 0, -4), true) && _commands[^1] == Protocol.BuildRallyMove(201, 3, -4),
            "Ctrl+right-click sets the worker rally on every friendly hall");
        sent = _commands.Count;
        Check(Buildings.HandleArmyRally(new[] { "ARMY_RALLY", "MOVE", "3", "-4" }) && Buildings.ArmyRally == new Vector3(3, 0, -4),
            "ARMY_RALLY MOVE stores the shared army rally");
        Check(!Buildings.HandleArmyRally(new[] { "ARMY_RALLY", "MOVE", "nan", "1" }) && !Buildings.HandleArmyRally(new[] { "ARMY_RALLY" }) &&
            Buildings.ArmyRally == new Vector3(3, 0, -4), "Malformed ARMY_RALLY is rejected without changing the rally");
        Check(Buildings.HandleArmyRally(new[] { "ARMY_RALLY", "CLEAR" }) && Buildings.ArmyRally == null, "ARMY_RALLY CLEAR removes it");
        Check(_commands.Count == sent, "Receiving the rally sends nothing");
        CheckEscortOrders();
        Check(Commands.ProductionView, "The commander is back on the production panel after the escort checks");

        CheckJobList();
        // TAB은 기어 배치를 열고 닫고(태엽 소리 한 번), 명령 패널의 쪽은 건드리지 않습니다.
        int switchSounds = 0;
        Action<string, float> heard = (name, _) => { if (name == "panel-switch") switchSounds++; };
        Sfx.Instance.Played += heard;
        ulong clock = 1_000_000;
        Sfx.ClockOverride = clock;
        InputEventKey Tab(bool echo = false) => new() { Pressed = true, Echo = echo, Keycode = Key.Tab, PhysicalKeycode = Key.Tab };
        Check(Gears.TryToggleView(Tab()) && Gears.IsGearView && Commands.ProductionView && switchSounds == 1,
            "TAB opens the minion lineup with the switch sound and leaves the production pages alone");
        Check(!Details.Visible, "The minion lineup takes the selection details' place");
        Check(Gears.TryToggleView(Tab(true)) && Gears.IsGearView && switchSounds == 1,
            "A held TAB neither switches again nor repeats the sound");
        Sfx.ClockOverride = clock += 1000;
        Check(Gears.TryToggleView(Tab()) && !Gears.IsGearView && Details.Visible && switchSounds == 2, "TAB closes the minion lineup");
        Check(Commands.ProductionView && JobList.Shown, "With nothing selected the panel shows the commander pages and the job list");
        SelectUnit(101);
        Check(!Commands.ProductionView, "Selecting a unit shows its commands");
        var tabs = GetNode<HBoxContainer>("SelectionUI/ProductionPages");
        Check(tabs.IsVisibleInTree() && tabs.GetChildCount() == 4, "All production tabs remain visible during selection");
        Check(Alerts.Covered(tabs.GetNode<Button>("Page1").GetGlobalRect().GetCenter(), 0),
            "Off-screen attack arrows keep off the production tabs above the panel");
        tabs.GetNode<Button>("Page2").EmitSignal(BaseButton.SignalName.Pressed);
        Check(Commands.ProductionView && Commands.Page == CommandPanel.ProductionPage.Build, "Clicking F2 opens buildings from a selection");
        Commands.ShowSelectionCommands();
        Check(Press(Key.F1) && Commands.ProductionView, "F1 shows the production page with the unit still selected");
        SelectUnit(101);
        Check(!Commands.ProductionView, "Selecting the same unit again switches back to its commands");
        Check(Press(Key.F2) && Commands.ProductionView, "F2 again");
        InvokeMain("SelectBox", new Rect2(-100000, -100000, 1, 1));
        if (Units.SelectedUnitIds.Count > 0) Check(!Commands.ProductionView, "A drag selection switches to the commands");
        Press(Key.F1);
        Gears.SetView(true);
        SelectUnit(101);
        Check(!Gears.IsGearView && Details.Visible, "Selecting a unit closes the minion lineup so its details show");
        InvokeMain("ClearSelection");
        Check(Commands.ProductionView, "Clearing the selection shows the commander pages again");
        Check(switchSounds == 2, "Switching by selecting makes no sound");
        Sfx.Instance.Played -= heard;
        Sfx.ClockOverride = null;
        CheckGatherIdleKey();
        CheckArmyCount();

        Receive("WELCOME 7 1 PILOT 200");
        Check(!CommanderIdle && !Commands.ProductionView && !Commands.ToggleProductionView() &&
            !Gears.TryToggleView(new InputEventKey { Pressed = true, Keycode = Key.Tab, PhysicalKeycode = Key.Tab }),
            "A hero player has no production pages or minion lineup");
        ArmyCount.Refresh();
        Check(!ArmyCount.Visible && ArmyCount.CrewTarget == 0, "A hero player has no unit counts and the worker target resets");
        Check(!Press(Key.F4) && !Commands.ProductionView, "A hero player has no production pages or zone shortcuts");
        Expect("A hero player with nothing selected sees an empty panel");
        sent = _commands.Count;
        _slots[11].EmitSignal(BaseButton.SignalName.Pressed);
        Check(_commands.Count == sent, "An empty slot sends nothing");
        Receive("WELCOME 7 1 COMMANDER");
        Expect("Becoming commander again shows the production panel", CommanderBoard);
        Receive("WELCOME 7 1 COMMANDER");
        Expect("Reconnecting as commander returns to the production panel", CommanderBoard);
    }

    // F1 생산 · F2 건물 · F3 업그레이드 · F4 구역: 각 쪽은 같은 칸 키를 씁니다. 숫자 키는 늘 부대 호출입니다.
    private void CheckProductionPages()
    {
        Check(Commands.Page == CommandPanel.ProductionPage.Units, "The production panel opens on F1, units");
        Check(!Press(Key.Key1) && Commands.Page == CommandPanel.ProductionPage.Units, "Number keys are left to control groups");
        Check(Press(Key.F2) && Commands.Page == CommandPanel.ProductionPage.Build, "F2 opens the building page");
        Expect("F2 lists every building and job cancel; zones moved to F4", BuildBoard);
        int sent = _commands.Count;
        _slots[12].EmitSignal(BaseButton.SignalName.Pressed);
        Check(Placement.CancellingJobs && _commands.Count == sent, "V picks up the job cancel tool without sending anything");
        Placement.Cancel();
        if (!_slots[4].Disabled)
        {
            _slots[4].EmitSignal(BaseButton.SignalName.Pressed);
            Check(Placement.Active && Commands.ProductionView, "A on the build page starts placing a barracks on the production panel");
            Placement.Cancel();
        }
        Check(Press(Key.F3) && Commands.Page == CommandPanel.ProductionPage.Upgrades, "F3 opens the upgrade page");
        Expect("F3 lists the HQ tier and the research", UpgradeBoard());
        ExpectUpgradeNames();
        if (Units.PanelPick(BuildingCatalog.Forge, forge => Units.ArmyUpgradeBlockReason(forge, true)) == null)
            Check(_slots[8].Disabled && ((CommandSlot)_slots[8]).Warning == Lang.F("{0} 필요", BuildingCatalog.Name(BuildingCatalog.Forge)),
                "Research without its building is locked with a reason");
        Check(Units.PanelPick(BuildingCatalog.TownHall, Units.TownHallUpgradeBlockReason)?.BuildingId == 201,
            "F3 uses the friendly hall without selecting it");
        sent = _commands.Count;
        if (_slots[8].Disabled)
        {
            _slots[8].EmitSignal(BaseButton.SignalName.Pressed);
            Check(_commands.Count == sent, "A locked research sends nothing");
        }
        Check(Press(Key.F4) && Commands.Page == CommandPanel.ProductionPage.Zones, "F4 opens the zone page");
        Expect("F4 lists the storage and gathering zones and the eraser", ZoneBoard);
        Check(Press(Key.F1) && Commands.Page == CommandPanel.ProductionPage.Units, "F1 opens the units page");
        CheckPageKeys();
        Commands.ToggleProductionView();
        Check(!Commands.ProductionView && Press(Key.F3) && Commands.ProductionView && Commands.Page == CommandPanel.ProductionPage.Upgrades,
            "On the command panel an F key opens the production panel at that page");
        Check(Press(Key.F1) && Commands.ToggleProductionView() && !Commands.ProductionView && Commands.ToggleProductionView() &&
            Commands.Page == CommandPanel.ProductionPage.Units, "TAB returns to the last page");
    }

    // 쪽 키(기본 Ctrl+Q·W·E·R)는 고른 것이 있어도 그 쪽을 열고, 칸 키는 그대로 명령을 실행합니다. 설정에서 바꾼 키는 바로 듣습니다.
    private void CheckPageKeys()
    {
        const string path = "user://page-key-checks.cfg";
        DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
        Settings.Instance.Load(path);
        bool Chord(Key key, bool ctrl, bool pressed = true) => Commands.TryHandleShortcut(
            new InputEventKey { Pressed = pressed, Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl });
        int sent = _commands.Count;
        foreach (var (key, page) in new[] { (Key.W, CommandPanel.ProductionPage.Build), (Key.E, CommandPanel.ProductionPage.Upgrades),
            (Key.R, CommandPanel.ProductionPage.Zones), (Key.Q, CommandPanel.ProductionPage.Units) })
        {
            Commands.SetProductionView(false);
            Check(Chord(key, true) && Commands.ProductionView && Commands.Page == page, $"Ctrl+{key} opens {page} from the command panel");
            Check(Chord(key, false) && _commands.Count == sent && !Placement.Active, "Letting go of Ctrl first does not run the cell under the held key");
            Chord(key, false, pressed: false);
        }
        Check(Settings.Instance.SetPageKey(1, new Shortcut(Key.T)) && Chord(Key.T, false) && Commands.Page == CommandPanel.ProductionPage.Build,
            "A page key chosen in the settings opens its page");
        Chord(Key.T, false, pressed: false);
        Check(!Chord(Key.W, true) && Commands.Page == CommandPanel.ProductionPage.Build, "The replaced key no longer opens a page");
        Settings.Instance.Load(Settings.DefaultPath);
        DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
        Commands.SetProductionPage(CommandPanel.ProductionPage.Units);
    }

    // 왼쪽 위 보유 유닛 수와 크루 목표 수 [-] [n] [+]: 서버 CREW_TARGET을 보여 주고 버튼은 새 목표를 보냅니다.
    private void CheckArmyCount()
    {
        ArmyCount.Refresh();
        int crews = Units.LiveUnits.Count(u => u.OwnerId == Units.LocalPlayerId && u.UnitType == UnitCatalog.Crew && !u.IsDying);
        Check(ArmyCount.Visible && ArmyCount.CountOf(UnitCatalog.Crew) == crews, $"The commander sees their worker count ({crews})");
        Receive("CREW_TARGET 12");
        Check(ArmyCount.CrewTarget == 12 && ArmyCount.TargetText == "12", "CREW_TARGET shows the server's target");
        int sent = _commands.Count;
        ArmyCount.Step(+1);
        Check(_commands.Count == sent + 1 && _commands[^1] == "CREW_TARGET 13" && ArmyCount.TargetText == "13", "[+] sends the next target and shows it");
        ArmyCount.Step(-1);
        Check(_commands[^1] == "CREW_TARGET 12", "[-] sends one less");
        Receive("CREW_TARGET 0");
        sent = _commands.Count;
        ArmyCount.Step(-1);
        Check(_commands.Count == sent && ArmyCount.CrewTarget == 0, "The target never goes below 0");
        Receive("CREW_TARGET x");
        Check(ArmyCount.CrewTarget == 0, "A malformed CREW_TARGET is ignored");
    }

    // ` 키: 어느 패널을 보든 쉬는 크루를 보냅니다. F 칸 키는 더 이상 이 명령을 부르지 않습니다.
    private void CheckGatherIdleKey()
    {
        int sent = _commands.Count;
        Check(Press(Key.Quoteleft) && _commands.Count == sent + 1 && _commands[^1] == "GATHER_IDLE", "` sends idle workers on the pages");
        SelectUnit(101);
        Check(Press(Key.Quoteleft) && _commands.Count == sent + 2 && _commands[^1] == "GATHER_IDLE", "` also works with a unit selected");
        InvokeMain("ClearSelection");
        Check(_commands.Count == sent + 2, "Nothing else was sent");
        // 자원 패널 아래 생산 현황: 우리 HQ 대기열을 종류·수·진행률로 보여 주고, 비면 숨습니다.
        Receive("QUEUE 201 40 9801:0:7:1 9802:0:7:1");
        ProductionQueue.Refresh();
        Check(ProductionQueue.Visible && ProductionQueue.Entries.Any(e =>
                e.Name == UnitCatalog.Name(UnitCatalog.Crew) && e.State == Lang.F("×{0} · {1}%", 2, 40)),
            "The production status lists two queued workers and the head's progress: " + string.Join(", ", ProductionQueue.Entries.Select(e => e.Name + " " + e.State)));
        Receive("QUEUE 201 0");
        ProductionQueue.Refresh();
        Check(ProductionQueue.Entries.All(e => e.Name != UnitCatalog.Name(UnitCatalog.Crew)), "An emptied queue drops its line");
    }

    private bool Press(Key key)
    {
        var press = new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true };
        bool handled = Commands.TryHandleShortcut(press);
        Commands.TryHandleShortcut(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
        return handled;
    }

    // 생산 패널의 작업 목록: JOB을 줄로 보여 주고(위험·대기·가는 중·짓는 중), ✕는 JOB_CANCEL, 끝난 작업은 사라집니다.
    private void CheckJobList()
    {
        Check(JobList != null && !JobList.Visible, "The job list waits for jobs");
        Receive($"JOB 950 1 {BuildingCatalog.Tower} -16 10 0 0 0 0");
        Receive($"JOB 951 1 {BuildingCatalog.Barracks} -6 10 101 0 1 0");
        Receive("JOB 952 2 0 3 4 0 0 0 0"); // The retired trimming kind is refused.
        Check(JobList.Visible && JobList.RowTexts.Count == 2, $"The production panel lists the builds: {string.Join(" | ", JobList.RowTexts)}");
        Check(JobList.HeaderText == Lang.F("작업 {0} · 위험 {1}", 2, 1), $"The header counts jobs and danger: {JobList.HeaderText}");
        Check(JobList.RowTexts[1] == BuildingCatalog.Name(BuildingCatalog.Barracks) + " · " + Lang.T("공격받는 중"),
            "A job whose worker fled shows danger");
        Receive($"JOB 955 1 {BuildingCatalog.Barracks} 6 10 0 0 0 150");
        Receive("JOB 956 4 0 -20 12 101 0 0 100");
        Receive("JOB 957 4 0 -20 12 0 0 0 50");
        Receive("JOB 958 5 2 -8 2 0 0 0 30");
        Check(JobList.RowTexts.Count == 5 &&
            JobList.RowTexts[2] == BuildingCatalog.Name(BuildingCatalog.Barracks) + " · " + Lang.F("자재 {0} 기다림", 150) &&
            JobList.RowTexts[3] == Lang.F("자재 운반 {0}짐", 2) + " · " + Lang.F("대기 {0}", 1) &&
            JobList.RowTexts[4] == Lang.F("흘린 더미 줍기 {0}개", 1) + " · " + Lang.F("대기 {0}", 1),
            $"Builds show missing materials, loads and pickups are summed: {string.Join(" | ", JobList.RowTexts)}");
        Check(JobList.GetNodeOrNull<Button>("Content/Rows/Row3/Cancel") == null, "Loads cannot be cancelled on their own");
        foreach (uint id in new uint[] { 955, 956, 957, 958 }) Receive($"JOB {id} 0");
        int sent = _commands.Count;
        JobList.GetNode<Button>("Content/Rows/Row0/Cancel").EmitSignal(BaseButton.SignalName.Pressed);
        Check(_commands.Count == sent + 1 && _commands[^1] == Protocol.BuildCancelJob(950), "✕ cancels that job");
        foreach (uint id in new uint[] { 950, 951, 952 }) Receive($"JOB {id} 0");
        Check(!JobList.Visible, "The list hides once every job is done");
    }

    private bool CommanderIdle => Units.LocalTeam != 0 && Units.CommanderControl && !Units.Spectating &&
        Units.SelectedUnitIds.Count == 0 && Units.InspectedUnit == null && !IsInstanceValid(Buildings.SelectedBuilding);

    private bool BuildPage => Commands.ProductionView && Commands.Page == CommandPanel.ProductionPage.Build;
    private bool UnitsPage => Commands.ProductionView && Commands.Page == CommandPanel.ProductionPage.Units;

    // 생산 패널 F1(기본): Q 크루, W·E·R 인력 사무소, S 공장 유닛(A는 지운 화염기계 자리). 쉬는 크루 채집은 ` 키로만 부릅니다.
    private static (int Slot, string Text)[] CommanderBoard => new[]
    {
        (7, UnitCatalog.Name(UnitCatalog.Crew) + "(Q)"), (8, UnitCatalog.Name(UnitCatalog.Rammer) + "(W)"),
        (9, UnitCatalog.Name(UnitCatalog.Nailer) + "(E)"), (10, UnitCatalog.Name(UnitCatalog.Ash) + "(R)"),
        (5, UnitCatalog.Name(UnitCatalog.PourCannon) + "(S)")
    };

    // F2: 모든 건물과 작업 취소(V). Q·W는 지운 브랜치·다듬기 자리, C는 F4로 옮긴 구역 자리라 비어 있습니다.
    private static (int Slot, string Text)[] BuildBoard => new[]
    {
        (9, BuildingCatalog.Name(BuildingCatalog.OilDerrick) + "(E)"),
        (10, BuildingCatalog.Name(BuildingCatalog.Tower) + "(R)"), (4, BuildingCatalog.Name(BuildingCatalog.Barracks) + "(A)"),
        (5, BuildingCatalog.Name(BuildingCatalog.Forge) + "(S)"), (6, BuildingCatalog.Name(BuildingCatalog.Workshop) + "(D)"),
        (11, BuildingCatalog.Name(BuildingCatalog.ResearchLab) + "(F)"), (1, BuildingCatalog.Name(BuildingCatalog.CoalDrill) + "(Z)"),
        (2, BuildingCatalog.Name(BuildingCatalog.Tunnel) + "(X)"), (12, Cap("작업 취소", "V"))
    };

    // F4: Q 저장 · W 채집 · E 벌목 · R 구역 지우기
    private static (int Slot, string Text)[] ZoneBoard => new[]
    {
        (7, Cap("저장 구역", "Q")), (8, Cap("채집 구역", "W")), (9, Cap("구역 지우기", "E"))
    };

    private (int Slot, string Text)[] PageEntries(CommandPanel.ProductionPage page) => page switch
    {
        CommandPanel.ProductionPage.Build => BuildBoard,
        CommandPanel.ProductionPage.Upgrades => UpgradeBoard(),
        CommandPanel.ProductionPage.Zones => ZoneBoard,
        _ => CommanderBoard
    };

    // F3: Q HQ 티어 · W 공격력 · E 체력 · A 아이템 할인 · S 근접병 강화. 띠의 상태(단계·완료)는 서버 값이라 이름만 봅니다.
    private (int Slot, string Text)[] UpgradeBoard() => new[] { 7, 8, 9, 4, 5 }.Select(number => (number, Caption(number))).ToArray();

    private void ExpectUpgradeNames()
    {
        foreach ((int number, string name, string key) in new[] { (8, "공격력 연구", "W"), (9, "체력 연구", "E"), (4, "아이템 할인", "A") })
            Check(Caption(number).StartsWith(Cap(name, key)), $"F3 {key} is {name}: {Caption(number)}");
        string plate = Lang.F("{0} 강화", UnitCatalog.Name(UnitCatalog.Rammer)) + "(S)";
        Check(Caption(5).StartsWith(plate), $"F3 S is the knight plate: {Caption(5)}");
        var tier = Buildings.TeamTier(Units.LocalTeam);
        string hq = tier.TopTier ? Lang.F("{0}티어", tier.Tier) + "(Q)" : Lang.F("{0}티어 업그레이드", tier.Upgrading ? tier.TargetTier : tier.Tier + 1) + "(Q)";
        Check(Caption(7).StartsWith(hq), $"F3 Q is the HQ tier upgrade: {Caption(7)}");
    }

    private static uint? ProductionUnit(int number) => number switch
    {
        7 => UnitCatalog.Crew, 8 => UnitCatalog.Rammer, 9 => UnitCatalog.Nailer, 10 => UnitCatalog.Ash,
        5 => UnitCatalog.PourCannon, _ => null
    };

    // A command's caption in the current language: its name and hotkey, e.g. 공장(A).
    private static string Cap(string name, string key) => Lang.T(name) + $"({key})";

    // Production terms as the barracks and workshop buttons print them.
    // Units made from crews list how many with the cost.
    private static string TrainTerms(int wood, int oil, double seconds, int crews = 1) =>
        Lang.F("목재 {0:N0} · 기름 {1:N0} · 크루 {2} · {3:0.##}초", wood, oil, crews, seconds);

    // The icons in a command's tooltip cost row, e.g. "wood,oil,time"; empty without a cost row.
    private static string TermIcons(Button slot)
    {
        var tip = ((CommandSlot)slot)._MakeCustomTooltip(slot.TooltipText) as Control;
        if (tip == null) return "";
        var row = tip.FindChild("Terms", true, false);
        string icons = row == null ? "" : string.Join(",", row.GetChildren().Select(item => item.Name.ToString()));
        tip.Free();
        return icons;
    }

    // The building a menu caption names, e.g. "공장(A)"; null for other captions.
    private static uint? MenuBuilding(string caption)
    {
        int key = caption.IndexOf('(');
        string name = key < 0 ? caption : caption[..key];
        for (uint type = BuildingCatalog.Store; type <= BuildingCatalog.Last; type++)
            if (BuildingCatalog.Name(type) == name) return type;
        return null;
    }

    private void CheckTierConstructionRequirements()
    {
        PlayerInput input = GetNode<PlayerInput>("PlayerInput");
        SelectUnit(101);
        Placement.Cancel();
        KeyStroke(input, Key.X);
        ExpectTierTwoMenu("X opens the tier-two construction menu");
        Receive("TEAM_TIER 1 3 201 0 0 0");
        int before = _commands.Count;
        Check(_slots[4].Disabled && _slots[5].Disabled && _slots[7].Disabled && _slots[8].Disabled &&
            !Units.RequestBuild(BuildingCatalog.Workshop, Vector3.Zero, 101) &&
            !Units.RequestBuild(BuildingCatalog.CoalDrill, Vector3.Zero, 101) &&
            !Placement.Begin(BuildingCatalog.ResearchLab) && !Placement.Begin(BuildingCatalog.Tunnel),
            "New construction stays locked without server definitions even at the highest team tier");

        // 임의의 조건을 주입해 클라이언트가 '항상 2티어'를 복제하지 않는지 확인합니다.
        Receive("REQUIRES_TIER BUILDING 8 3");
        Receive("REQUIRES_TIER BUILDING 9 2");
        Receive("REQUIRES_TIER BUILDING 10 2");
        Receive("REQUIRES_TIER BUILDING 11 3");
        Buildings.ResetTeamTiers();
        Check(_slots[4].Disabled && _slots[5].Disabled && _slots[7].Disabled && _slots[8].Disabled, "Missing team state counts as tier one");
        Receive("TEAM_TIER 1 1 201 2 4 9");
        Receive("TEAM_TIER 2 3 203 0 0 0");
        Check(_slots[4].Disabled && _slots[5].Disabled && _slots[7].Disabled && _slots[8].Disabled,
            "An ongoing upgrade and the enemy team's completed tier cannot unlock local construction");
        foreach (string invalid in new[] { "REQUIRES_TIER BUILDING 8 0", "REQUIRES_TIER BUILDING 8 4",
            "REQUIRES_TIER BUILDING 8 -1", "REQUIRES_TIER BUILDING 8 bad", "REQUIRES_TIER BUILDING 8 1 extra",
            "REQUIRES_TIER UNIT 8 1", "REQUIRES_TIER BUILDING bad 1" }) Receive(invalid);
        _slots[4].EmitSignal(BaseButton.SignalName.Pressed);
        KeyStroke(input, Key.A);
        Check(Commands.IsBuildMenuOpen && !Placement.Active && _commands.Count == before,
            "Malformed definitions, locked buttons and shortcuts cannot request a building");

        Receive("TEAM_TIER 1 2 201 3 7 11");
        Check(_slots[4].Disabled && !_slots[5].Disabled && !_slots[7].Disabled && _slots[8].Disabled &&
            _slots[4].TooltipText.Contains(Lang.F("HQ {0}티어 완료 필요", 3)) && _slots[8].TooltipText.Contains(Lang.F("HQ {0}티어 완료 필요", 3)),
            "Each button follows its own server-defined completed tier while the next upgrade runs");
        Receive("TEAM_TIER 1 3 201 0 0 0");
        Check(!_slots[4].Disabled && !_slots[5].Disabled && !_slots[7].Disabled && !_slots[8].Disabled,
            "Completion immediately unlocks an already-open construction menu");

        var requested = new List<uint>();
        Commands.BuildRequested += requested.Add;
        try
        {
            Commands.CancelMenu();
            input._UnhandledInput(KeyEvent(Key.X, true));
            input._UnhandledInput(KeyEvent(Key.X, true, echo: true));
            Check(Commands.IsBuildMenuOpen && requested.Count == 0,
                "Holding the key that opens construction does not also choose a building");
            input._Input(KeyEvent(Key.X, false));
            foreach ((Key key, uint type) in new[] { (Key.A, BuildingCatalog.Workshop), (Key.S, BuildingCatalog.ResearchLab),
                (Key.Q, BuildingCatalog.CoalDrill), (Key.W, BuildingCatalog.Tunnel) })
            {
                if (!Commands.IsBuildMenuOpen) KeyStroke(input, Key.X);
                int count = requested.Count;
                KeyStroke(input, key);
                Check(requested.Count == count + 1 && requested[^1] == type && Placement.Active && !Commands.IsBuildMenuOpen,
                    $"{key} starts the synchronized type {type} preview and returns to worker commands");
                Placement.Cancel();
                Check(Units.RequestBuild(type, new Vector3(-20, 0, 2), 101) && _commands[^1] == $"BUILD {type} -20 2 101",
                    $"Unlocked type {type} keeps the normal BUILD framing");
            }
        }
        finally { Commands.BuildRequested -= requested.Add; }

        Check(Placement.Begin(BuildingCatalog.Workshop), "The unlocked workshop can begin placement");
        Receive("TEAM_TIER 1 2 201 0 0 0");
        before = _commands.Count;
        Placement.TryPlace(Units.Camera.UnprojectPosition(new Vector3(-20, 0, 2)));
        Check(!Placement.CanPlace && !Units.RequestBuild(BuildingCatalog.Workshop, Vector3.Zero, 101) && _commands.Count == before,
            "A changed requirement blocks an already-active preview and direct BUILD requests");
        Placement.Cancel();
        Buildings.ResetTeamTiers();
        Commands.CancelMenu();
    }

    private void CheckTownHallTiers()
    {
        SelectBuilding(201);
        Receive("TEAM_TIER 1 1 201 0 0 0");
        Receive("STOCK 0 37");
        Receive("STOCK 2 11");
        int sent = _commands.Count;
        _slots[1].EmitSignal(BaseButton.SignalName.Pressed);
        Units.RequestUpgradeTownHall();
        Check(_slots[1].Disabled && _commands.Count == sent && !Buildings.TeamTier(1).HasUpgradeTerms &&
            _slots[1].TooltipText.Contains(Lang.T("업그레이드 정보 수신 대기")), "Legacy tier snapshots display state but cannot guess upgrade costs");
        Receive("TEAM_TIER 1 1 201 0 0 0 37 11 13");
        Receive("STOCK 0 36");
        Units.RequestUpgradeTownHall();
        Check(_slots[1].Disabled && _commands.Count == sent && _slots[1].TooltipText.Contains(Lang.F("목재 {0:N0} · 기름 {1:N0} · {2:0.##}초", 37, 11, 13)) &&
            _slots[1].TooltipText.Contains(Lang.T("나무 부족")),
            "Upgrade tooltip and wood gate use arbitrary server-provided terms");
        Receive("STOCK 0 37");
        Receive("STOCK 2 10");
        KeyStroke(GetNode<PlayerInput>("PlayerInput"), Key.Z);
        _slots[1].EmitSignal(BaseButton.SignalName.Pressed);
        Units.RequestUpgradeTownHall();
        Check(_slots[1].Disabled && _commands.Count == sent && _slots[1].TooltipText.Contains(Lang.T("기름 부족")),
            "Insufficient oil blocks hotkey, button and direct upgrade requests even with enough wood");
        foreach (string invalid in new[] { "STOCK 2 -1", "STOCK 2 oil", "STOCK 2 11 extra", "STOCK 2 999999999999999999999" }) Receive(invalid);
        Check(Buildings.CommanderOil == 10 && _slots[1].Disabled, "Malformed oil snapshots cannot unlock an upgrade");
        Receive("STOCK 2 11");
        Check(!_slots[1].Disabled, "Receiving enough oil immediately unlocks the selected hall");
        Receive("QUEUE 201 10 9800:0:7:1");
        KeyStroke(GetNode<PlayerInput>("PlayerInput"), Key.Z);
        Check(_slots[1].Disabled && _commands.Count == sent, "Queued worker blocks Z upgrade");
        Receive("QUEUE 201 0");
        KeyStroke(GetNode<PlayerInput>("PlayerInput"), Key.Z);
        Check(_commands.Count == sent + 1 && _commands[^1] == "UPGRADE_TOWNHALL 201" &&
            Buildings.TeamTier(1).Tier == 1 && Buildings.CommanderWood == 37 && Buildings.CommanderOil == 11,
            "Z sends exactly the selected hall, without predicting tier or charging either resource");
        Receive("TEAM_TIER 1 1 201 2 6.5 13 37 11 13");
        sent = _commands.Count;
        _slots[1].EmitSignal(BaseButton.SignalName.Pressed);
        Units.RequestUpgradeTownHall();
        Units.RequestTrainCrew();
        var progress = GetNode<SelectionDetails>("SelectionUI/SelectionDetails").FindChildren("ProductionProgress", "ProgressBar", true, false).OfType<ProgressBar>().Single();
        Check(_slots[1].Disabled && _slots[7].Disabled && progress.Value == 50 && progress.IsVisibleInTree() &&
            _commands.Count == sent, "Server progress disables duplicate upgrade and worker production");
        TeamTierSnapshot accepted = Buildings.TeamTier(1);
        foreach (string invalid in new[] { "TEAM_TIER 1 1 201 3 6.5 13", "TEAM_TIER 1 1 201 2 14 13", "TEAM_TIER 1 1 201 0 1 13",
            "TEAM_TIER 1 4 201 0 0 0", "TEAM_TIER 1 1 201 2 NaN 13", "TEAM_TIER 1 1 201 0 0 0 -1 11 13",
            "TEAM_TIER 1 1 201 0 0 0 37 -1 13", "TEAM_TIER 1 1 201 0 0 0 37 11 NaN", "TEAM_TIER 1 1 201 0 0 0 37 11 0",
            "TEAM_TIER 1 1 201 0 0 0 37 11", "TEAM_TIER 1 3 201 0 0 0 37 11 13", "TEAM_TIER 1 1 201 0 0 0 37 11 13 extra" }) Receive(invalid);
        Check(Buildings.TeamTier(1) == accepted, "Malformed tier or cost snapshots preserve valid progress and upgrade terms");
        Receive("TEAM_TIER 1 1 201 2 6.5 13");
        Check(progress.Value == 50 && _slots[7].Disabled && !Buildings.TeamTier(1).HasUpgradeTerms,
            "Legacy progress remains visible while clearing any previously known cost terms");
        Receive("TEAM_TIER 2 2 203 3 9.5 19 61 23 19");
        Check(Buildings.TeamTier(2).TargetTier == 3 && Buildings.TeamTier(1).Tier == 1, "Enemy public tier is stored independently");
        Receive("TEAM_TIER 1 2 201 0 0 0 61 23 19");
        Receive("STOCK 0 61");
        Check(_slots[1].Disabled && !_slots[7].Disabled && _slots[1].TooltipText.Contains(Lang.F("목재 {0:N0} · 기름 {1:N0} · {2:0.##}초", 61, 23, 19)), "Tier transition uses new server costs and requires additional oil");
        Receive("STOCK 2 23");
        _slots[1].EmitSignal(BaseButton.SignalName.Pressed);
        Check(_commands.Count == sent + 1 && _commands[^1] == "UPGRADE_TOWNHALL 201", "Tier three button uses the same authoritative command");
        Receive("TEAM_TIER 1 3 201 0 0 0 0 0 0");
        sent = _commands.Count;
        Units.RequestUpgradeTownHall();
        Check(_slots[1].Disabled && _commands.Count == sent && ((CommandSlot)_slots[1]).Detail == Lang.T("최고 단계"), "Tier three is the maximum and shows no obsolete costs");
        Receive("TEAM_TIER 1 2 201 0 0 0 0 0 0");
        Units.RequestUpgradeTownHall();
        Check(Buildings.TeamTier(1) is { Tier: 2, TopTier: true } && _slots[1].Disabled && _commands.Count == sent &&
            Caption(1) == Lang.F("{0}티어", 2) + " " + Lang.T("최고 단계") &&
            Units.TownHallUpgradeBlockReason(Buildings.LiveBuildings.First(b => b.BuildingId == 201)) == Lang.T("최고 단계"),
            "Zero next-tier terms make the current tier the top even below three");
        foreach (string invalid in new[] { "TEAM_TIER 1 1 201 2 4 9 0 0 0", "TEAM_TIER 1 1 201 0 0 0 0 0 -1" }) Receive(invalid);
        Check(Buildings.TeamTier(1) is { Tier: 2, TopTier: true }, "An upgrade cannot run toward no next tier");
        SelectBuilding(203);
        Units.RequestUpgradeTownHall();
        Check(_commands.Count == sent, "Enemy hall cannot be upgraded");
        Receive("WELCOME 7 1 PILOT 200");
        SelectBuilding(201);
        Receive("STOCK 0 37");
        Receive("STOCK 2 11");
        Units.RequestUpgradeTownHall();
        Check(_commands.Count == sent && Buildings.TeamTier(1).Tier == 1 && Buildings.TeamTier(2).Tier == 1 &&
            Buildings.CommanderWood == 0 && Buildings.CommanderOil == 0 && !Buildings.TeamTier(1).HasUpgradeTerms,
            "Hero role cannot upgrade or cache commander stock; role change clears stale terms and balances");
        Receive("WELCOME 7 1 COMMANDER");
        SelectBuilding(201);
        Receive("STOCK 0 100");
    }

    // Research terms and progress come only from ARMY_UPGRADE; the client predicts nothing.
    private void CheckForgeResearch()
    {
        Receive("BUILDING 5 206 1 0 14 0");
        SelectBuilding(206);
        Check(Caption(7) == Cap("공격력 연구", "Q") + " " + Lang.F("{0}단계", 1) && Caption(8) == Cap("체력 연구", "W") + " " + Lang.F("{0}단계", 1) && _slots[7].Disabled && _slots[8].Disabled,
            "A forge shows both researches, locked until the server sends terms");
        Receive("ARMY_UPGRADE 1 0 0 15 5 0 0 0 0 300 120 45 0 0 0 0 300 120 45");
        foreach (string line in new[] { "GEAR_UPGRADE_STEP 100 40 4", "GEAR_UPGRADE_STEP 102 20 1.5",
                     "GEAR_UPGRADE_STEP 1 99 99", "GEAR_UPGRADE_STEP 101 -1 2", "GEAR_UPGRADE_STEP 101 nan 2", "GEAR_UPGRADE_STEP 101 30" })
            Receive(line);
        Receive("STOCK 0 299");
        Receive("STOCK 2 120");
        int sent = _commands.Count;
        KeyStroke(GetNode<PlayerInput>("PlayerInput"), Key.Q);
        Check(_slots[7].Disabled && _commands.Count == sent && _slots[7].TooltipText.Contains(Lang.F("목재 {0:N0} · 기름 {1:N0} · {2:0.##}초", 300, 120, 45)) &&
            _slots[7].TooltipText.Contains(Lang.F("병력 기본 {0} +{1}% (크루·파일럿 제외) · 현재 {2}/{3}단계", Lang.T("공격력"), 15, 0, 5)),
            "Research cost, step and maximum level come from the server and gate the button");
        string melee = Lang.T("근접"), healing = Lang.T("치유");
        Check(_slots[7].TooltipText.Contains($"{melee} +4 · {healing} +1.5") && _slots[8].TooltipText.Contains($"{melee} +40 · {healing} +20") &&
            !_slots[7].TooltipText.Contains(Lang.T("원거리")) && !_slots[7].TooltipText.Contains("+99"),
            "Minion per-level gains come from valid GEAR_UPGRADE_STEP lines only");
        Receive("STOCK 0 300");
        Receive("STOCK 2 119");
        KeyStroke(GetNode<PlayerInput>("PlayerInput"), Key.Q);
        Check(_slots[7].Disabled && _commands.Count == sent && _slots[7].TooltipText.Contains(Lang.T("기름 부족")), "Research needs its oil too");
        Receive("STOCK 2 120");
        KeyStroke(GetNode<PlayerInput>("PlayerInput"), Key.Q);
        Check(_commands.Count == sent + 1 && _commands[^1] == "UPGRADE_ARMY 206 ATTACK" && Buildings.ArmyUpgrade(1).AttackLevel == 0,
            "Q sends attack research for the selected forge without predicting the result");
        Receive("ARMY_UPGRADE 1 0 0 15 5 206 1 30 45 300 120 45 0 0 0 0 300 120 45");
        sent = _commands.Count;
        KeyStroke(GetNode<PlayerInput>("PlayerInput"), Key.W);
        Check(_slots[7].Disabled && _slots[8].Disabled && Caption(7) == Cap("공격력 연구", "Q") + " " + Lang.F("{0}단계 {1}초", 1, 30) && _commands.Count == sent,
            "A researching forge blocks a second research and shows server progress");
        foreach (string invalid in new[] { "ARMY_UPGRADE 1 6 0 15 5 0 0 0 0 0 0 0 0 0 0 0 300 120 45",
                     "ARMY_UPGRADE 1 0 0 15 5 206 2 30 45 300 120 45 0 0 0 0 300 120 45",
                     "ARMY_UPGRADE 1 0 0 15 5 206 1 50 45 300 120 45 0 0 0 0 300 120 45",
                     "ARMY_UPGRADE 1 0 0 15 5 0 0 0 0 300 120 45 0 0 0 0 0 0 0", "ARMY_UPGRADE 1 0 0 15",
                     "ARMY_UPGRADE 1 0 0 15 0 0 0 0 300 45 0 0 0 0 300 45" }) // The old format without oil or the maximum.
            Receive(invalid);
        Check(Buildings.ArmyUpgrade(1).Attack.Remaining == 30, "Malformed research snapshots preserve valid progress");
        Receive("ARMY_UPGRADE 1 4 0 15 5 0 0 0 0 350 350 70 0 0 0 0 300 120 45");
        Check(Caption(7) == Cap("공격력 연구", "Q") + " " + Lang.F("{0}단계", 5), "Levels past the old third come from the server's maximum");
        Receive("ARMY_UPGRADE 1 5 0 15 5 0 0 0 0 0 0 0 0 0 0 0 300 120 45");
        Receive("STOCK 0 1000");
        Check(_slots[7].Disabled && Caption(7) == Cap("공격력 연구", "Q") + " " + Lang.T("최고 단계") && !_slots[8].Disabled, "Max attack level leaves HP research available");
        KeyStroke(GetNode<PlayerInput>("PlayerInput"), Key.W);
        Check(_commands[^1] == "UPGRADE_ARMY 206 HP", "W sends HP research");
        Receive("ARMY_UPGRADE 2 1 0 15 5 0 0 0 0 500 200 60 0 0 0 0 300 120 45");
        Check(Buildings.ArmyUpgrade(2).AttackLevel == 1 && Buildings.ArmyUpgrade(1).AttackLevel == 5, "Enemy research is stored independently");
        Receive("REMOVE 206");
        Receive("STOCK 0 100");
    }

    private void CheckCombatCommands()
    {
        var input = GetNode<PlayerInput>("PlayerInput");
        Unit crew = Units.LiveUnits.Single(unit => unit.UnitId == 101);
        Unit rammer = Units.LiveUnits.Single(unit => unit.UnitId == 102);
        SelectUnit(101);
        Units.ToggleSelection(rammer);
        Receive("STATE 101 GATHER 17 0 1");
        UnitState state = crew.State;
        Vector3 position = crew.GlobalPosition;
        foreach ((int slot, string verb) in new[] { (5, "STOP"), (6, "HOLD") })
        {
            int before = _commands.Count;
            _slots[4].EmitSignal(BaseButton.SignalName.Pressed);
            Check(input.IsAttackTargeting && _commands.Count == before, "Attack button enters the existing A targeting mode");
            int bytes = (int)_wire.Length;
            _slots[slot].EmitSignal(BaseButton.SignalName.Pressed);
            input._PhysicsProcess(0);
            string[] parts = _commands[^1].Split(' ');
            Check(_commands.Count == before + 1 && parts[0] == verb && parts.Length == 3 &&
                parts.Skip(1).ToHashSet().SetEquals(new[] { "101", "102" }) &&
                Encoding.UTF8.GetString(_wire.ToArray().AsSpan(bytes)) == _commands[^1] + System.Environment.NewLine,
                "One button press sends selected IDs through Main/Net without client coordinates");
            Check(!input.IsAttackTargeting && crew.State == state && crew.GlobalPosition == position,
                "Stop/hold exit targeting and wait for server state and position");
        }
        foreach (Key key in new[] { Key.S, Key.D })
        {
            int before = _commands.Count;
            Vector3 camera = Units.Camera.Position;
            try
            {
                Input.ParseInputEvent(KeyEvent(key, true));
                Input.FlushBufferedEvents();
                input._UnhandledInput(KeyEvent(key, true, echo: true));
                input._PhysicsProcess(0);
                Units.Camera.Call("_process", .1);
                Check(_commands.Count == before + 1 && _commands[^1].StartsWith(key == Key.S ? "STOP " : "HOLD ") &&
                    Units.Camera.Position.IsEqualApprox(camera), "S/D issue one order, ignore repetition and do not pan the camera");
                InvokeMain("ClearSelection");
                Units.Camera.Call("_process", .1);
                Check(Units.Camera.Position.IsEqualApprox(camera), "Losing selection does not turn a held command key into camera movement");
            }
            finally
            {
                Input.ParseInputEvent(KeyEvent(key, false));
                Input.FlushBufferedEvents();
                Units.Camera.Call("_process", 0);
                Units.Camera.Position = camera;
                SelectUnit(101);
                Units.ToggleSelection(rammer);
            }
        }
        int sent = _commands.Count;
        foreach (uint id in new uint[] { 103, 104, 105 })
        {
            SelectUnit(id);
            _slots[5].EmitSignal(BaseButton.SignalName.Pressed);
            _slots[6].EmitSignal(BaseButton.SignalName.Pressed);
            Units.RequestStop();
            Units.RequestHold();
        }
        InvokeMain("ClearSelection");
        Units.RequestStop();
        Units.RequestHold();
        Check(_commands.Count == sent, "Foreign inspection and empty selection cannot stop or hold units");
        SelectUnit(101);
        Receive("STATE 101 HOLD 17 0 1");
        Check(crew.State.Activity == UnitActivity.Hold && SelectionDetails.ActivityText(crew.State, true).Contains(Lang.T("위치 사수")),
            "Server HOLD state reaches the selection display");
    }

    private void CheckTierMenu()
    {
        PlayerInput input = GetNode<PlayerInput>("PlayerInput");
        var requested = new List<uint>();
        Commands.BuildRequested += requested.Add;
        try
        {
            // Arbitrary terms prove the build menu shows BUILD_DEF and copies no numbers of its own.
            Receive($"BUILD_DEF {BuildingCatalog.OilDerrick} 37 0 12.5");
            Receive($"BUILD_DEF {BuildingCatalog.CoalDrill} 61 29 17.5");
            Receive($"BUILD_DEF {BuildingCatalog.Fortress} 1 1 1");
            Receive($"BUILD_DEF {BuildingCatalog.Supply} 1 1 1");
            _slots[1].EmitSignal(BaseButton.SignalName.Pressed);
            ExpectTierMenu("The lower-left worker button opens the tier-one construction menu");
            Check(_slots[9].TooltipText.Contains(Lang.F("목재 {0:N0} · 기름 {1:N0} · {2:0.##}초", 37, 0, 12.5)),
                "The derrick's tooltip shows the server's cost and time");
            Check(Caption(7) == "" && _slots[7].Disabled, "The removed branch leaves the tier-one Q cell empty");
            Check(Buildings.BuildingTerms(BuildingCatalog.Supply) == null && Caption(8) == "" && _slots[8].Disabled,
                "The removed quarters are not accepted from the wire and the retired trimming W cell stays empty");
            KeyStroke(input, Key.W);
            Check(Placement?.Active != true && Commands.IsBuildMenuOpen, "W in the tier-one menu does nothing now");
            KeyStroke(input, Key.C);
            Check(Placement?.Active != true && !Commands.IsBuildMenuOpen, "C goes back from the tier-one menu");
            CheckZonePage(input);
            _slots[1].EmitSignal(BaseButton.SignalName.Pressed);
            Check(_slots[4].TooltipText.Contains(Lang.T("생산 가능")) && _slots[4].TooltipText.Contains(UnitCatalog.Name(UnitCatalog.Rammer)) &&
                _slots[4].TooltipText.Contains(UnitCatalog.Name(UnitCatalog.Ash)), "The barracks tooltip lists the units it trains");
            Check(TermIcons(_slots[9]) == "wood,time", "A wood-only building shows only wood and time in its cost row");
            Check(!_slots[10].Disabled, "Tower construction is available with the updated server definition");
            KeyStroke(input, Key.X);
            ExpectTierMenu("X inside the tier-one menu is an empty cell and keeps the menu");
            KeyStroke(input, Key.C);
            _slots[2].EmitSignal(BaseButton.SignalName.Pressed);
            ExpectTierTwoMenu("The X worker button opens the tier-two construction menu");
            Check(_slots[7].TooltipText.Contains(Lang.T("나무 없이 목재 채집")) &&
                _slots[8].TooltipText.Contains(Lang.T("Q: 다른 곳에 출구 설치")),
                "The tier-two menu explains the coal drill's wood and the tunnel's exit");
            Check(TermIcons(_slots[7]) == "wood,oil,time", "The coal drill's cost row shows wood, oil and time");
            Check(TermIcons(_slots[8]) == "", "A building whose terms have not arrived shows no cost row");
            KeyStroke(input, Key.C);
            ExpectUnit("C leaves the tier-two menu");
            KeyStroke(input, Key.Z);
            Check(_slots[9].TooltipText.Contains(Lang.T("유전 지대에만 건설")), "The derrick menu explains its oilfield-only restriction");
            Check(!Commands.TryHandleShortcut(new InputEventKey { Pressed = true, Keycode = Key.Q, ShiftPressed = true }),
                "Modified keys are not reinterpreted as plain building shortcuts");
            KeyStroke(input, Key.C);
            ExpectUnit("C returns to the default worker panel");
            KeyStroke(input, Key.Z);
            KeyStroke(input, Key.Escape);
            ExpectUnit("Escape returns to the default worker panel");

            foreach ((int slot, Key key, uint type) in new[]
            {
                (9, Key.E, BuildingCatalog.OilDerrick), (10, Key.R, BuildingCatalog.Tower),
                (4, Key.A, BuildingCatalog.Barracks), (5, Key.S, BuildingCatalog.Forge)
            })
            {
                _slots[1].EmitSignal(BaseButton.SignalName.Pressed);
                int before = requested.Count;
                _slots[slot].EmitSignal(BaseButton.SignalName.Pressed);
                Check(requested.Count == before + 1 && requested[^1] == type,
                    $"Slot {slot} requests exactly one construction of type {type}");
                ExpectUnit("A building selection returns to the default panel before placement");
                KeyStroke(input, Key.Z);
                before = requested.Count;
                input._UnhandledInput(KeyEvent(key, true));
                input._UnhandledInput(KeyEvent(key, true, echo: true));
                Check(requested.Count == before + 1 && requested[^1] == type && !input.IsAttackTargeting,
                    $"{key} requests one type {type}, while key repetition cannot enter attack targeting");
                Check(!Commands.IsBuildMenuOpen, "Choosing a building closes the menu");
                input._Input(KeyEvent(key, false));
            }

            // Input의 실제 물리 키 상태를 사용해 프레임마다 폴링하는 카메라까지 확인합니다.
            // 키보드는 카메라를 움직이지 않습니다. 문자 키는 명령과 스킬에 씁니다.
            Vector3 cameraPosition = Units.Camera.Position;
            try
            {
                KeyStroke(input, Key.Z);
                Input.ParseInputEvent(KeyEvent(Key.E, true));
                Input.FlushBufferedEvents();
                Check(!Commands.IsBuildMenuOpen && requested[^1] == BuildingCatalog.OilDerrick,
                    "A real E event selects the derrick through the PlayerInput path");
                foreach (Key key in new[] { Key.Q, Key.S, Key.D, Key.Up, Key.Down, Key.Left, Key.Right })
                    Input.ParseInputEvent(KeyEvent(key, true));
                Input.FlushBufferedEvents();
                Units.Camera.Call("_process", .1);
                Check(Units.Camera.Position.IsEqualApprox(cameraPosition), "Held letter and arrow keys never pan the camera");
            }
            finally
            {
                foreach (Key key in new[] { Key.E, Key.Q, Key.S, Key.D, Key.Up, Key.Down, Key.Left, Key.Right })
                    Input.ParseInputEvent(KeyEvent(key, false));
                Input.FlushBufferedEvents();
                Units.Camera.Position = cameraPosition;
            }

            KeyStroke(input, Key.A);
            Check(input.IsAttackTargeting, "A still activates attack targeting outside the construction menu");
            KeyStroke(input, Key.Z);
            Check(!input.IsAttackTargeting && Commands.IsBuildMenuOpen,
                "Opening the construction menu exits attack targeting");
            SelectUnit(102);
            Check(!Commands.IsBuildMenuOpen, "Changing selection closes the construction menu");
            SelectUnit(101);
            KeyStroke(input, Key.Z);
            GetWindow().EmitSignal(Window.SignalName.FocusExited);
            Check(!Commands.IsBuildMenuOpen, "Losing window focus closes the construction menu");
            KeyStroke(input, Key.Z);
            input.ResetInteraction();
            Check(!Commands.IsBuildMenuOpen, "Session reset closes the construction menu");

            int group = 0;
            void OnGroup(int number, bool save, bool focus) { group = number; }
            input.ControlGroupRequested += OnGroup;
            try
            {
                KeyStroke(input, Key.Z);
                KeyStroke(input, Key.Key1);
                input._PhysicsProcess(0);
                Check(group == 1 && !Commands.IsBuildMenuOpen,
                    "Number-row control groups retain their input path and close the construction menu");
            }
            finally { input.ControlGroupRequested -= OnGroup; }
            ExpectUnit("Menu checks leave the normal worker commands visible");
        }
        finally
        {
            Commands.BuildRequested -= requested.Add;
            input.ResetInteraction();
        }
    }

    private void ExpectTierMenu(string message)
    {
        Expect(message, (9, Cap("시추탑", "E")), (10, Cap("감시탑", "R")), (4, Cap("인력 사무소", "A")),
            (5, Cap("비허가 실험실", "S")), (3, Cap("뒤로", "C")));
    }

    private void ExpectTierTwoMenu(string message)
    {
        Expect(message, (7, Cap("석탄 시추기", "Q")), (8, Cap("땅굴", "W")), (4, Cap("공장", "A")), (5, Cap("기술연구소", "S")), (3, Cap("뒤로", "C")));
    }

    private static InputEventKey KeyEvent(Key key, bool pressed, bool echo = false) =>
        new() { Keycode = key, PhysicalKeycode = key, Pressed = pressed, Echo = echo };

    // 생산 패널 F4 구역 쪽: 고른 크루가 있어도 F4가 생산 패널의 구역 쪽을 열고, Q 저장 · W 채집 · E 지우기
    // 도구를 집습니다. 쥔 도구 칸은 강조되고, 같은 키를 다시 누르면 내려놓습니다. 끝나면 명령 패널로 돌아갑니다.
    private void CheckZonePage(PlayerInput input)
    {
        KeyStroke(input, Key.F4);
        Check(Commands.ProductionView && Commands.Page == CommandPanel.ProductionPage.Zones, "F4 opens the zone page over the worker panel");
        (Key Key, ZoneKind Kind)[] tools = { (Key.Q, ZoneKind.Store), (Key.W, ZoneKind.Gather), (Key.E, BuildingPlacement.EraseZones) };
        foreach ((Key key, ZoneKind kind) in tools)
        {
            KeyStroke(input, key);
            Check(Placement.PlacingZone && Placement.ZoneTool == kind, $"{key} on the zone page picks up the {kind} zone tool");
        }
        Commands._Process(0);
        Check(((CommandSlot)_slots[9]).ToolActive && !((CommandSlot)_slots[7]).ToolActive && ((CommandSlot)_slots[9]).Status == "", "Highlight only the held tool without a caption");
        KeyStroke(input, Key.E);
        Check(!Placement.Active, "Pressing the held tool's key again puts it down");
        Check(((CommandSlot)_slots[10]).CommandName == "", "The zone page has no fourth tool now that the clearing zone is gone");
        _slots[8].EmitSignal(BaseButton.SignalName.Pressed);
        Check(Placement.PlacingZone && Placement.ZoneTool == ZoneKind.Gather, "The W cell picks up the gathering zone tool");
        Placement.Cancel();
        Check(!Commands.TryHandleShortcut(new InputEventKey { Pressed = true, Keycode = Key.F1, PhysicalKeycode = Key.F1, CtrlPressed = true }),
            "Modified F keys do not switch pages");
        Commands.SetProductionPage(CommandPanel.ProductionPage.Units);
        Commands.ToggleProductionView();
    }

    private static void KeyStroke(PlayerInput input, Key key)
    {
        if (key == Key.Escape) input._Input(KeyEvent(key, true));
        else input._UnhandledInput(KeyEvent(key, true));
        input._Input(KeyEvent(key, false));
    }

    private void CheckCrewTrain()
    {
        int commandsBefore = _commands.Count;
        int unitsBefore = Units.LiveUnits.Count;
        string stockBefore = Stock.GetNode<Label>("Resources/Resource0/Amount").Text;
        int bytesBefore = checked((int)_wire.Length);
        _slots[7].EmitSignal(BaseButton.SignalName.Pressed);
        string expected = $"TRAIN {Buildings.SelectedBuilding.BuildingId} 0";
        Check(_commands.Count == commandsBefore + 1 && _commands[^1] == expected,
            "One worker click includes the selected town hall and unit type, without a player ID");
        Check(Encoding.UTF8.GetString(_wire.ToArray().AsSpan(bytesBefore)) == expected + System.Environment.NewLine,
            "The existing Main and NetClient path writes exactly one correctly framed training line");
        Check(Units.LiveUnits.Count == unitsBefore && Stock.GetNode<Label>("Resources/Resource0/Amount").Text == stockBefore,
            "A training request does not create a local unit or deduct local stock");
        int beforeKey = _commands.Count;
        KeyStroke(GetNode<PlayerInput>("PlayerInput"), Key.Q);
        Check(_commands.Count == beforeKey + 1 && _commands[^1] == expected, "HQ Q trains a worker like its button");
        Expect("Sending a worker request preserves the hall selection", (7, Cap("크루", "Q")));
    }

    // Crews take longer the more crews and troops the commander has and cost more the more crews it has;
    // the button shows the server's current time, price and headcount (TRAIN_TIME) instead of working them out.
    private void CheckCrewTime()
    {
        Receive("TRAIN_DEF 0 0 0 0 6.5 0 0.25 0 7");
        Check(_slots[7].TooltipText.Contains(Lang.F("목재 {0:N0} · 기름 {1:N0} · {2:0.##}초", 0, 0, 6.5)) &&
            _slots[7].TooltipText.Contains(Lang.F("크루·병력 1명당 +{0:0.##}초", 0.25)) &&
            _slots[7].TooltipText.Contains(Lang.F("크루 1명당 목재 +{0:N0}", 7)),
            "Before TRAIN_TIME the worker button shows the base terms and the per-head rules");
        Receive("TRAIN_TIME 0 9.75 13 63");
        Check(_slots[7].TooltipText.Contains(Lang.F("목재 {0:N0} · 기름 {1:N0} · {2:0.##}초", 63, 0, 9.75)) &&
            _slots[7].TooltipText.Contains(Lang.F("크루·병력 1명당 +{0:0.##}초 (지금 {1}명)", 0.25, 13)),
            "The worker button shows the server's current time, price and headcount");
        foreach (string invalid in new[] { "TRAIN_TIME 0 -1 13 63", "TRAIN_TIME 0 NaN 13 63", "TRAIN_TIME 0 9 -1 63", "TRAIN_TIME 0 9 13 -1",
                     "TRAIN_TIME 99 9 1 63", "TRAIN_TIME 0 9 13", "TRAIN_TIME 0 9 13 63 extra" })
            Receive(invalid);
        Check(Buildings.TrainingTimeNow(UnitCatalog.Crew) == new TrainingTime(UnitCatalog.Crew, 9.75, 13, 63),
            "Malformed TRAIN_TIME lines are ignored");
        Receive("TRAIN_TIME 0 9.75 13 0"); // The later checks train crews with whatever wood they set.
    }

    private async Task CheckBarracksProduction()
    {
        Receive("BUILDING 4 601 1 -10 15 0");
        Receive("BUILDING 4 602 1 0 15 0");
        Receive("BUILDING 4 603 1 10 15 0");
        Receive("CONSTRUCTION 603 20");
        Receive("BUILDING 4 604 2 20 15 0");
        Receive("BUILDING_VISION 604 1"); // 조회할 적 건물은 실제 시야 스냅샷도 필요하다.
        Receive("HP 601 800 800");
        Receive("STATS 601 0 0 0 0 6 0");
        // Arbitrary terms prove barracks buttons follow TRAIN_DEF; the doctor also needs a standing forge.
        Receive("BUILDING 5 605 1 -20 15 0");
        Receive("REQUIRES UNIT 3 4 5");
        Receive("TRAIN_DEF 1 4 41 0 9.5 1 0 0 0");
        Receive("TRAIN_DEF 2 4 43 0 10.5 1 0 0 0");
        Receive("TRAIN_DEF 3 4 47 6 11.5 1 0 0 0");
        Receive("STOCK 0 100");
        Receive("STOCK 2 10");
        SelectBuilding(601);
        Expect("A completed friendly barracks trains both soldiers and the quack doctor",
            (7, UnitCatalog.Name(UnitCatalog.Rammer) + "(Q)"), (8, Cap("타카", "W")), (9, UnitCatalog.Name(UnitCatalog.Ash) + "(E)"));
        Check(_slots[7].TooltipText.Contains(TrainTerms(41, 0, 9.5)) && _slots[8].TooltipText.Contains(TrainTerms(43, 0, 10.5)) &&
            _slots[9].TooltipText.Contains(TrainTerms(47, 6, 11.5)), "Barracks buttons display the server's terms");
        // Troops with no production time come out as soon as the crew and its loads are in; the barracks then rests.
        Receive("TRAIN_DEF 1 4 41 0 0 1 0 7.5 0");
        Check(_slots[7].TooltipText.Contains(Lang.F("목재 {0:N0} · 기름 {1:N0} · 크루 {2} · 즉시", 41, 0, 1)) &&
            _slots[7].TooltipText.Contains(Lang.F("크루와 자원이 오면 바로 변신 · 건물 {0:0.##}초 재정비", 7.5)) &&
            !_slots[8].TooltipText.Contains(Lang.F("크루와 자원이 오면 바로 변신 · 건물 {0:0.##}초 재정비", 7.5)),
            "An instant troop shows no production time and the building's rest");
        Receive("TRAIN_DEF 1 4 41 0 9.5 1 0 0 0");
        int unitCount = Units.LiveUnits.Count;
        string stock = Stock.GetNode<Label>("Resources/Resource0/Amount").Text;
        foreach (int slot in new[] { 7, 8, 9 })
        {
            int before = _commands.Count, bytes = checked((int)_wire.Length);
            _slots[slot].EmitSignal(BaseButton.SignalName.Pressed);
            string expected = $"TRAIN 601 {slot - 6}";
            Check(_commands.Count == before + 1 && _commands[^1] == expected &&
                Encoding.UTF8.GetString(_wire.ToArray().AsSpan(bytes)) == expected + System.Environment.NewLine,
                "Each barracks button sends the selected building ID and correct unit type exactly once");
        }
        Check(Units.LiveUnits.Count == unitCount && Stock.GetNode<Label>("Resources/Resource0/Amount").Text == stock,
            "Training never predicts local spending or spawns a local soldier");
        Check(((CommandSlot)_slots[7]).Hotkey == "Q" && ((CommandSlot)_slots[8]).Hotkey == "W" && ((CommandSlot)_slots[9]).Hotkey == "E",
            "Barracks buttons show Q, W and E");
        PlayerInput input = GetNode<PlayerInput>("PlayerInput");
        foreach (var (key, type) in new[] { (Key.Q, 1), (Key.W, 2), (Key.E, 3) })
        {
            int before = _commands.Count;
            KeyStroke(input, key);
            Check(_commands.Count == before + 1 && _commands[^1] == $"TRAIN 601 {type}", $"Barracks {key} trains its button's unit once");
        }
        int count = _commands.Count;
        Units.RequestTrainCrew();
        Check(_commands.Count == count, "Barracks cannot train workers");
        Receive("QUEUE 601 25 1 2");
        var details = GetNode<SelectionDetails>("SelectionUI/SelectionDetails");
        var progress = details.FindChildren("ProductionProgress", "ProgressBar", true, false).OfType<ProgressBar>().Single();
        Check(progress.IsVisibleInTree() && progress.Value == 25 && !progress.ShowPercentage,
            "Server production fills a bar in the information panel without a percent button");
        Expect("Command slots contain only production actions",
            (7, UnitCatalog.Name(UnitCatalog.Rammer) + "(Q)"), (8, Cap("타카", "W")), (9, UnitCatalog.Name(UnitCatalog.Ash) + "(E)"));
        var queue = details.FindChildren("Queue", "HBoxContainer", true, false).OfType<HBoxContainer>().Single();
        Check(queue.GetChildCount() == 5 && queue.GetChild(0).GetChild<TextureRect>(0).Texture != null &&
            queue.GetChild(1).GetChild<TextureRect>(0).Texture != null && queue.GetChild(2).GetChild<TextureRect>(0).Texture == null,
            "Production queue shows current and waiting portraits, with vacant slots empty");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(details.GetGlobalRect().Encloses(queue.GetGlobalRect()), "Production queue fits inside the information panel");
        SelectBuilding(602);
        Check(!progress.IsVisibleInTree(), "Another empty producer hides the previous progress");
        Expect("Another barracks starts with its own empty queue",
            (7, UnitCatalog.Name(UnitCatalog.Rammer) + "(Q)"), (8, Cap("타카", "W")), (9, UnitCatalog.Name(UnitCatalog.Ash) + "(E)"));
        _slots[8].EmitSignal(BaseButton.SignalName.Pressed);
        Check(_commands[^1] == "TRAIN 602 2", "Changing selection changes the producer ID");
        Receive("QUEUE 602 75 2");
        SelectBuilding(601);
        Check(progress.Value == 25 && progress.IsVisibleInTree(), "Switching back restores the first building's progress");
        foreach (string invalid in new[]
        {
            "QUEUE 601 -1 1", "QUEUE 601 101 1", "QUEUE 601 25 0", "QUEUE 601 25 99",
            "QUEUE 601 25", "QUEUE 601 nope 1", "QUEUE 601 25 1 1 1 1 1 1", "QUEUE 0 25 1", "QUEUE 999 50 1"
        }) Receive(invalid);
        Check(progress.Value == 25, "Malformed queues cannot corrupt current progress");
        Receive("QUEUE 601 30 1 2 1 2 1");
        count = _commands.Count;
        _slots[7].EmitSignal(BaseButton.SignalName.Pressed);
        _slots[8].EmitSignal(BaseButton.SignalName.Pressed);
        Check(_slots[7].Disabled && _slots[8].Disabled && _commands.Count == count, "Full queue disables further production");
        Receive("QUEUE 601 100 1");
        Check(progress.Value == 100 && details.FindChildren("*", "Label", true, false).OfType<Label>().Any(label => label.IsVisibleInTree() && label.Text.Contains(Lang.T("출구 대기"))),
            "A completed unit with no exit keeps its full progress bar and waiting status");
        Receive("TRAIN_DEF 1 4 41 0 0 1 0 7.5 0");
        Receive("QUEUE 601 40 9101:1:7:1");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(progress.Value == 40 && details.FindChildren("*", "Label", true, false).OfType<Label>().Any(label => label.IsVisibleInTree() && label.Text.Contains(Lang.T("건물 재정비"))),
            "An instant troop inside a resting building shows the rest as its progress");
        Receive("QUEUE 601 0 9101:1:7:1");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(details.FindChildren("*", "Label", true, false).OfType<Label>().Any(label => label.IsVisibleInTree() && label.Text.Contains(Lang.T("자원 오는 중"))),
            "An instant troop with no progress is waiting for its loads");
        Receive("TRAIN_DEF 1 4 41 0 9.5 1 0 0 0");
        Receive("QUEUE 601 0");
        Check(!progress.IsVisibleInTree(), "Completing production hides the production area");
        Expect("Completing all work clears progress and unlocks both buttons", (7, UnitCatalog.Name(UnitCatalog.Rammer) + "(Q)"), (8, Cap("타카", "W")), (9, UnitCatalog.Name(UnitCatalog.Ash) + "(E)"));

        foreach (uint id in new uint[] { 603, 604 })
        {
            SelectBuilding(id);
            Expect("Unfinished or enemy barracks expose no production actions");
            count = _commands.Count;
            Units.RequestTrain(1);
            Units.RequestTrain(2);
            Check(_commands.Count == count, "Client rejects wrong-team and unfinished producers");
        }
        Receive("QUEUE 604 50 1");
        Check(Buildings.SelectedBuilding.ProductionQueue.Count == 0, "Enemy production snapshots are ignored");
        SelectBuilding(603);
        Receive("CONSTRUCTION 603 100");
        Expect("Finishing construction enables production immediately", (7, UnitCatalog.Name(UnitCatalog.Rammer) + "(Q)"), (8, Cap("타카", "W")), (9, UnitCatalog.Name(UnitCatalog.Ash) + "(E)"));
        Receive("REMOVE 603");
        Expect("Destroying the selected barracks clears its commands and progress");
        count = _commands.Count;
        Units.RequestTrain(1);
        Check(_commands.Count == count, "Destroyed producer ID cannot be reused");
        SelectBuilding(601);
        Receive("QUEUE 601 80 2");
        Receive("BUILDING 4 601 2 -10 15 0");
        Expect("Losing the barracks team hides production");
        Receive("BUILDING 4 601 1 -10 15 0");
        Check(Buildings.SelectedBuilding.ProductionQueue.Count == 0, "Changed ownership cannot expose stale queue state");
        SelectBuilding(201);
    }

    private async Task CheckCancellation()
    {
        SelectBuilding(601);
        Receive("QUEUE 601 40 9001:1:7:1 9002:2:7:1 9003:1:9:1");
        Building producer = Buildings.SelectedBuilding;
        Expect("Owned active production shows cancel", (7, UnitCatalog.Name(UnitCatalog.Rammer) + "(Q)"), (8, Cap("타카", "W")), (9, UnitCatalog.Name(UnitCatalog.Ash) + "(E)"), (3, Cap("생산 취소", "Esc")));
        Check(_slots[3].TooltipText.Contains("75%"), "Cancellation explains the refund rate");
        int beforeCells = _commands.Count;
        KeyStroke(GetNode<PlayerInput>("PlayerInput"), Key.C);
        KeyStroke(GetNode<PlayerInput>("PlayerInput"), Key.V);
        Check(_commands.Count == beforeCells, "C and V do not cancel production; only Esc does");
        var details = GetNode<SelectionDetails>("SelectionUI/SelectionDetails");
        var queue = details.FindChildren("Queue", "HBoxContainer", true, false).OfType<HBoxContainer>().Single();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        string stockBefore = Stock.GetNode<Label>("Resources/Resource0/Amount").Text;
        int before = _commands.Count;
        long bytes = _wire.Length;
        Vector2 click = queue.GetChild<Control>(1).GetGlobalRect().GetCenter();
        using (var down = new InputEventMouseButton { Position = click, GlobalPosition = click, ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left }) GetViewport().PushInput(down, true);
        using (var up = new InputEventMouseButton { Position = click, GlobalPosition = click, ButtonIndex = MouseButton.Left, Pressed = false }) GetViewport().PushInput(up, true);
        Check(_commands.Count == before + 1 && _commands[^1] == "CANCEL_TRAIN 601 9002" &&
            Encoding.UTF8.GetString(_wire.ToArray().AsSpan((int)bytes)) == "CANCEL_TRAIN 601 9002" + System.Environment.NewLine,
            "Clicking the queued portrait sends exactly that stable job ID");
        Check(producer.ProductionJobs.Count == 3 && producer.ProductionPercent == 40 && Stock.GetNode<Label>("Resources/Resource0/Amount").Text == stockBefore,
            "Cancel click does not predict queue removal, progress or refund");
        Check(Buildings.SelectedBuilding == producer && Units.SelectedUnitIds.Count == 0, "Queue click does not select the world beneath it");

        foreach (string malformed in new[] { "QUEUE 601 50 0:1:7:1", "QUEUE 601 50 9001:1:0:1", "QUEUE 601 50 9001:1:7:1 9001:2:7:1", "QUEUE 601 50 9001:1:7:1 2", "QUEUE 601 50 9001:4:7:1", "QUEUE 601 50 9001:1:7:8:1", "QUEUE 601 50 9001:1:7", "QUEUE 601 50 9001:1:7:2" }) Receive(malformed);
        Check(producer.ProductionPercent == 40 && producer.ProductionJobs.Count == 3, "Malformed job IDs and owners do not corrupt the queue");
        _slots[3].EmitSignal(BaseButton.SignalName.Pressed);
        Check(_commands[^1] == "CANCEL_TRAIN 601 9001", "Command button cancels active production");
        var input = GetNode<PlayerInput>("PlayerInput");
        before = _commands.Count;
        input._Input(KeyEvent(Key.Escape, true));
        input._Input(KeyEvent(Key.Escape, true, echo: true));
        input._Input(KeyEvent(Key.Escape, false));
        Check(_commands.Count == before + 1 && _commands[^1] == "CANCEL_TRAIN 601 9001", "Escape repeats do not cancel multiple items");
        Receive("QUEUE 601 0 9002:2:7:0 9003:1:9:1");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(!producer.ProductionJobs[0].Inside && producer.ProductionJobs[1].Inside &&
            details.FindChildren("*", "Label", true, false).OfType<Label>().Any(label => label.Text.Contains(Lang.T("크루 오는 중"))),
            "A job whose worker is still walking is shown as on the way");
        before = _commands.Count;
        Units.RequestCancelTraining(producer, 9001);
        Units.RequestCancelTraining(producer, 9003);
        Check(_commands.Count == before, "Stale jobs and another payer's reservation cannot be canceled");
        Receive("QUEUE 601 0 9003:1:9:1 9004:2:7:1");
        Check(_slots[3].Disabled, "Another player's active production has no cancel action");
        Units.RequestCancelTraining(producer, 9004);
        Check(_commands[^1] == "CANCEL_TRAIN 601 9004", "The player can still cancel their own waiting job");
        Receive("QUEUE 601 0");
        before = _commands.Count;
        Units.RequestCancelTraining(producer, 9004);
        Check(_commands.Count == before && _slots[3].Disabled, "An empty queue cannot send stale cancellations");

        Receive("BUILDING 6 701 1 -15 18 0");
        Receive("CONSTRUCTION 701 35 7");
        Receive("HP 701 140 400");
        SelectBuilding(701);
        Building site = Buildings.SelectedBuilding;
        Expect("The payer can cancel unfinished construction", (3, Cap("건설 취소", "Esc")));
        _slots[3].EmitSignal(BaseButton.SignalName.Pressed);
        Check(_commands[^1] == "CANCEL_BUILD 701" && Buildings.TryGetBuilding(701, out _) && site.ConstructionPercent == 35,
            "Construction click sends the building ID and waits for authoritative removal");
        before = _commands.Count;
        KeyStroke(input, Key.Escape);
        Check(_commands.Count == before + 1 && _commands[^1] == "CANCEL_BUILD 701", "Escape cancels owned construction");
        Receive("CONSTRUCTION 701 35 9");
        Expect("Same-team construction funded by someone else cannot be canceled");
        before = _commands.Count;
        Units.RequestCancelConstruction(site);
        Check(_commands.Count == before, "The current builder or team does not replace the payer");
        Receive("CONSTRUCTION 701 35 7");
        Receive("CONSTRUCTION 701 100 7");
        Expect("Completed construction no longer offers cancellation");
        Units.RequestCancelConstruction(site);
        Check(_commands.Count == before, "Completed buildings cannot be canceled");
        Receive("CONSTRUCTION 701 35 7");
        Receive("BUILDING 6 701 2 -15 18 0");
        Expect("Enemy construction cannot be canceled");
        Units.RequestCancelConstruction(site);
        Check(_commands.Count == before, "Wrong-team cancellation cannot be sent");
        Receive("BUILDING 6 701 1 -15 18 0");
        Receive("REMOVE 701");
        Receive("STOCK 0 212");
        Units.RequestCancelConstruction(site);
        Check(_commands.Count == before && Stock.GetNode<Label>("Resources/Resource0/Amount").Text == "212", "Server removal and refund apply once; stale building references cannot cancel");
        SelectBuilding(201);
    }

    private void CheckNoCrewTrain(string message)
    {
        int commandsBefore = _commands.Count;
        long bytesBefore = _wire.Length;
        _slots[7].EmitSignal(BaseButton.SignalName.Pressed);
        Units.RequestTrainCrew();
        Check(_commands.Count == commandsBefore && _wire.Length == bytesBefore, message);
    }

    private void SelectUnit(uint id) => InvokeMain("SelectUnit", Units.LiveUnits.Single(unit => unit.UnitId == id));

    private void SelectBuilding(uint id)
    {
        Check(Buildings.TryGetBuilding(id, out Building building), $"Building {id} exists");
        InvokeMain("SelectBuilding", building);
    }

    private string Caption(int number) => ((CommandSlot)_slots[number]).Caption;

    private int Cell(int number) => _slots[number].GetIndex();

    // Every button sits on the cell of its hotkey, read Q W E R / A S D F / Z X C V; Esc takes the bottom-right cell
    // and the idle-crew button (`) keeps the F cell.
    private void ExpectKeyCells(string message)
    {
        foreach (CommandSlot slot in Commands.GetNode("Slots").GetChildren().OfType<CommandSlot>())
        {
            int cell = slot.Hotkey == "Esc" ? 11 : slot.Hotkey == "`" ? 7 : slot.Hotkey.Length == 1 ? "QWERASDFZXCV".IndexOf(slot.Hotkey) : slot.GetIndex();
            Check(cell == slot.GetIndex(), $"{message}: {slot.Caption} sits in cell {slot.GetIndex()}, not its key's cell {cell}");
        }
    }

    private void BeginSession(uint player, uint team)
    {
        Receive($"MAP 2 {Map.MapHash}");
        Receive("WORLD_READY");
        Receive($"WELCOME {player} {team} COMMANDER");
    }

    private void Receive(string message) => InvokeMain("OnMessage", message);
    private void InvokeMain(string name, params object[] args) => typeof(Main).GetMethod(name, PrivateInstance).Invoke(this, args);

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
