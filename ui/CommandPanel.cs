using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// 선택한 일꾼의 건설 메뉴, HQ·인력 사무소의 생산 버튼, 조병창 연구 버튼을 표시합니다. 생산 진행도는 정보 패널에 표시합니다.
public partial class CommandPanel : PanelContainer
{
    [Export] public UnitManager Units;
    [Export] public BuildingManager Buildings;

    public event Action<uint> BuildRequested;
    public event Action RoadRequested;
    public event Action GatherIdleRequested;
    public event Action JobCancelRequested;
    public event Action BuildMenuOpened;
    public event Action AttackRequested;
    public event Action StopRequested;
    public event Action HoldRequested;
    public event Action SiegeRequested;
    public event Action<Building> TunnelExitRequested;
    public event Action<bool> ProductionViewChanged;
    public event Action<ZoneKind> ZoneRequested;
    public bool IsBuildMenuOpen => _buildTier != 0;
    // 한 패널(2026-12-14 사용자 결정으로 생산·명령 패널 나누기를 취소): 유닛이나 건물을 고르면 그 명령을, 아무것도 고르지
    // 않았거나 F1~F4를 누르면 지휘관의 쪽(노동자·병력 생산, 건물, 업그레이드, 구역)을 보여 줍니다. 쪽을 보는 중에 무엇이든
    // 고르면(클릭·끌기·부대 호출, 이미 고른 것을 다시 골라도) 바로 그 명령으로 돌아옵니다. ProductionView는 쪽을 보는 중이라는 뜻입니다.
    // TAB은 이 패널이 아니라 미니언 배치(MinionPanel)를 엽니다.
    public bool ProductionView { get; private set; }
    private bool _wasCommander;
    // 생산 패널의 네 쪽: F1 유닛 생산, F2 건물, F3 업그레이드, F4 구역(2026-12-14 사용자 결정). 각 쪽은 Q W E R / A S D F / Z X C V를 씁니다.
    // F1~F4는 명령 패널을 보고 있어도 생산 패널의 그 쪽을 엽니다. 숫자 키는 늘 부대 호출입니다.
    public enum ProductionPage { Units = 1, Build = 2, Upgrades = 3, Zones = 4 }
    public ProductionPage Page { get; private set; } = ProductionPage.Units;
    private HBoxContainer _pageTabs;
    // F1~F4 생산 탭 줄. 패널 위로 삐져나오지만 자식이 아니라 부모의 형제라, 화면 밖 알림이 피할 판에 따로 넣는다.
    public Control PageTabs => _pageTabs;
    private readonly Button[] _pageButtons = new Button[4];
    private enum DisplayMode { Unset, Empty, ProductionBuild, ProductionUnits, ProductionUpgrades, ProductionZones, Units, Workers, BuildTierOne, BuildTierTwo, TownHall, Barracks, Workshop, Forge, ResearchLab, Tunnel, Pump, Construction }
    // Slots keep their old numpad numbers (7 8 9 / 4 5 6 / 1 2 3, plus 10 11 12) as identities for commands and
    // hotkeys; ArrangeSlots decides where each one sits in the 4x3 grid.
    private static readonly int[] SlotNumbers = { 7, 8, 9, 10, 4, 5, 6, 11, 1, 2, 3, 12 };
    private readonly CommandSlot[] _slots = new CommandSlot[12];
    private readonly List<StyleBoxFlat> _styles = new();
    private readonly HashSet<Key> _heldMenuKeys = new();
    private GridContainer _grid;
    private SelectionPortraits _portraits;
    private DisplayMode _display;
    private int _buildTier; // The worker's open construction menu: 0 none, 1 (Z) or 2 (X).
    private bool BuildMenu => _display is DisplayMode.BuildTierOne or DisplayMode.BuildTierTwo;
    private static bool IsProduction(DisplayMode mode) => mode is DisplayMode.ProductionBuild or DisplayMode.ProductionUnits or DisplayMode.ProductionUpgrades or DisplayMode.ProductionZones;
    private DisplayMode ProductionDisplay => Page switch
    {
        ProductionPage.Build => DisplayMode.ProductionBuild,
        ProductionPage.Upgrades => DisplayMode.ProductionUpgrades,
        ProductionPage.Zones => DisplayMode.ProductionZones,
        _ => DisplayMode.ProductionUnits
    };

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        MouseForcePassScrollEvents = false;
        Theme = GD.Load<Theme>("res://ui/HudTheme.tres"); // The HUD theme also frames the tooltips
        AddThemeStyleboxOverride("panel", Hud.Casting(11));
        _portraits = new SelectionPortraits { Name = "Portraits" };
        AddChild(_portraits);

        // Cast metal cells with a worn brass edge; an empty cell sinks flat into the plate.
        var empty = HudCell.Make(Hud.IronDeep, Hud.EdgeFaint, raised: false, margin: 0);
        var normal = HudCell.Make(Hud.MetalPanel, Hud.WornBrass, margin: 0);
        var hover = HudCell.Make(Hud.IronHover, Hud.AccentBrass, margin: 0);
        var pressed = HudCell.Make(new Color("352e21"), Hud.ActiveGlow, margin: 0);
        _grid = new GridContainer { Name = "Slots", Columns = 4 };
        _grid.AddThemeConstantOverride("h_separation", 4);
        _grid.AddThemeConstantOverride("v_separation", 6);
        AddChild(_grid);
        for (int i = 0; i < SlotNumbers.Length; i++)
        {
            var slot = new CommandSlot
            {
                Name = $"Slot{SlotNumbers[i]}", Disabled = true, CustomMinimumSize = new Vector2(56, 56),
                SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill,
                FocusMode = FocusModeEnum.None, MouseFilter = MouseFilterEnum.Stop,
                MouseForcePassScrollEvents = false
            };
            slot.AddThemeStyleboxOverride("normal", normal);
            slot.AddThemeStyleboxOverride("hover", hover);
            slot.AddThemeStyleboxOverride("pressed", pressed);
            slot.AddThemeStyleboxOverride("disabled", empty);
            int number = SlotNumbers[i];
            slot.Pressed += () => RequestSlot(number);
            _grid.AddChild(slot);
            _slots[i] = slot;
        }
        if (GodotObject.IsInstanceValid(Units))
        {
            Units.SelectionChanged += OnSelectionChanged;
            Units.CommandStateChanged += RefreshProduction;
        }
        if (GodotObject.IsInstanceValid(Buildings))
        {
            Buildings.SelectionChanged += OnSelectionChanged;
            Buildings.ProductionChanged += RefreshProduction;
            Buildings.RequirementsChanged += RefreshProduction;
            Buildings.TunnelLinkChanged += RefreshProduction;
            Buildings.PumpStaffChanged += RefreshProduction;
        }
        GetWindow().FocusExited += OnFocusExited;
        BuildPageTabs();
        RefreshSelection();
    }

    // 지휘관은 선택 중에도 F1~F4로 생산 쪽을 열 수 있습니다.
    private void BuildPageTabs()
    {
        _pageTabs = new HBoxContainer { Name = "ProductionPages", Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        _pageTabs.AddThemeConstantOverride("separation", 2);
        _pageTabs.SetAnchorsPreset(LayoutPreset.BottomRight);
        _pageTabs.OffsetLeft = OffsetLeft + 5;
        _pageTabs.OffsetRight = OffsetRight - 5;
        _pageTabs.GrowHorizontal = GrowDirection.Begin;
        _pageTabs.GrowVertical = GrowDirection.Begin;
        (ProductionPage Page, string Key, string Name)[] pages =
        {
            (ProductionPage.Units, "F1", Lang.T("생산")), (ProductionPage.Build, "F2", Lang.T("건물")),
            (ProductionPage.Upgrades, "F3", Lang.T("업그레이드")), (ProductionPage.Zones, "F4", Lang.T("구역"))
        };
        for (int i = 0; i < pages.Length; i++)
        {
            ProductionPage page = pages[i].Page;
            var button = new Button
            {
                Name = $"Page{(int)page}", Text = pages[i].Name, FocusMode = FocusModeEnum.None,
                SizeFlagsHorizontal = SizeFlags.ExpandFill, Theme = Theme, Alignment = HorizontalAlignment.Center
            };
            // 네 탭을 명령 칸에 맞춥니다. 키(F1~F4)는 이름 위 작은 글씨입니다.
            button.AddThemeFontSizeOverride("font_size", 11);
            var key = new Label { Name = "Key", Text = pages[i].Key, MouseFilter = MouseFilterEnum.Ignore, Position = new Vector2(4, -1) };
            Hud.Paint(key, 10, Hud.Brass, outline: true);
            button.AddChild(key);
            button.Pressed += () => SetProductionPage(page);
            _pageTabs.AddChild(button);
            _pageButtons[i] = button;
        }
        CallDeferred(MethodName.AttachPageTabs);
    }

    private void AttachPageTabs()
    {
        if (GetParent() is Node parent && _pageTabs.GetParent() == null) parent.AddChild(_pageTabs);
        VisibilityChanged += RefreshPageTabs;
        RefreshPageTabs();
        // Set the height after applying the compact page styles.
        _pageTabs.OffsetTop = OffsetTop - 32;
        _pageTabs.OffsetBottom = OffsetTop + 1;
    }

    private void RefreshPageTabs()
    {
        if (!GodotObject.IsInstanceValid(_pageTabs)) return;
        _pageTabs.Visible = CanProduce && Visible;
        for (int i = 0; i < _pageButtons.Length; i++)
        {
            Hud.ApplyTab(_pageButtons[i], ProductionView && (int)Page == i + 1, page: true);
        }
    }

    // 생산 패널의 그 쪽을 엽니다(탭이나 F1~F4). 명령 패널을 보고 있었으면 생산 패널로 바꿉니다.
    public bool SetProductionPage(ProductionPage page)
    {
        if (!CanProduce) return false;
        Page = page;
        SetMenuOpen(0);
        if (!ProductionView) SetProductionView(true);
        else RefreshSelection();
        RefreshPageTabs();
        return true;
    }


    private CommandSlot Slot(int number) => _slots[Array.IndexOf(SlotNumbers, number)];

    private StyleBoxFlat Keep(StyleBoxFlat style)
    {
        _styles.Add(style);
        return style;
    }

    private static Texture2D Icon(string name) => GD.Load<Texture2D>($"res://ui/icons/{name}.svg");
    private Texture2D UnitIcon(uint type) => _portraits.GetPortrait(Units.SceneFor(type));
    private Texture2D BuildingIcon(uint type) => _portraits.GetPortrait(Buildings.SceneFor(type));

    // Each command sits on its hotkey's cell (Q W E R / A S D F / Z X C V), which the slot numbers already follow,
    // and that key runs it (TryHandleShortcut). Cancel (Esc) has no cell of its own and takes the free bottom-right one.
    private void ArrangeSlots(DisplayMode mode)
    {
        bool cancel = mode is DisplayMode.TownHall or DisplayMode.Barracks or DisplayMode.Workshop or DisplayMode.Construction;
        for (int i = 0; i < SlotNumbers.Length; i++)
        {
            int number = SlotNumbers[i];
            if (cancel && number is 3 or 12) number = number == 3 ? 12 : 3;
            _grid.MoveChild(Slot(number), i);
        }
    }

    private bool CanProduce => GodotObject.IsInstanceValid(Units) && Units.LocalTeam != 0 && Units.CommanderControl && !Units.Spectating;
    private bool NothingSelected => GodotObject.IsInstanceValid(Units) && Units.SelectedUnitIds.Count == 0 && Units.InspectedUnit == null &&
        !(GodotObject.IsInstanceValid(Buildings) && GodotObject.IsInstanceValid(Buildings.SelectedBuilding));

    public void SetProductionView(bool on)
    {
        on &= CanProduce;
        if (ProductionView == on) return;
        ProductionView = on;
        SetMenuOpen(0);
        RefreshSelection();
        RefreshPageTabs();
        ProductionViewChanged?.Invoke(on);
    }

    public bool ToggleProductionView()
    {
        if (!CanProduce) return false;
        SetProductionView(!ProductionView);
        return true;
    }

    // 역할을 새로 받으면(재접속 포함) 다음 갱신 때 아무것도 고르지 않은 지휘관은 생산 패널부터 다시 시작합니다.
    public void RestartProductionView() => _wasCommander = false;

    // 노동자 패널: 건설 메뉴(Z·X)·쉬는 노동자 채집·작업 취소. 생산 패널은 쪽마다 나눠 둡니다.
    private static bool BoardPanel(DisplayMode mode) => mode is DisplayMode.Workers;

    private void RefreshSelection()
    {
        DisplayMode next = ProductionView && CanProduce ? ProductionDisplay : DisplayMode.Empty;
        if (next == DisplayMode.Empty && GodotObject.IsInstanceValid(Units) && Units.LocalTeam != 0)
        {
            if (Units.SelectedUnitIds.Count > 0) next = Units.TryGetSelectedWorker(out _) ? DisplayMode.Workers : DisplayMode.Units;
            else if (Units.InspectedUnit == null && GodotObject.IsInstanceValid(Buildings))
            {
                Building selected = Buildings.SelectedBuilding;
                if (GodotObject.IsInstanceValid(selected) && !selected.IsQueuedForDeletion() &&
                    selected.SideId == Units.LocalTeam)
                    next = selected.IsUnderConstruction ? Units.CanCancelConstruction(selected) ? DisplayMode.Construction : DisplayMode.Empty : selected.BuildingType switch
                    {
                        BuildingCatalog.TownHall => DisplayMode.TownHall,
                        BuildingCatalog.Barracks => DisplayMode.Barracks,
                        BuildingCatalog.Workshop => DisplayMode.Workshop,
                        BuildingCatalog.Forge => DisplayMode.Forge,
                        BuildingCatalog.ResearchLab => DisplayMode.ResearchLab,
                        BuildingCatalog.Tunnel => DisplayMode.Tunnel,
                        BuildingCatalog.OilDerrick or BuildingCatalog.CoalDrill => DisplayMode.Pump,
                        _ => DisplayMode.Empty
                    };
            }
        }
        if (!BoardPanel(next)) SetMenuOpen(0);
        else if (_buildTier != 0) next = _buildTier == 1 ? DisplayMode.BuildTierOne : DisplayMode.BuildTierTwo;
        if (next == _display) { RefreshProduction(); return; }
        _display = next;
        ArrangeSlots(next);
        for (int i = 0; i < _slots.Length; i++)
        {
            (string name, string key, Texture2D icon) = (next, SlotNumbers[i]) switch
            {
                (DisplayMode.Units or DisplayMode.Workers, 4) => (Lang.T("공격"), "A", Icon("command-attack")),
                (DisplayMode.Units or DisplayMode.Workers, 5) => (Lang.T("정지"), "S", Icon("command-stop")),
                (DisplayMode.Units or DisplayMode.Workers, 6) => (Lang.T("홀드"), "D", Icon("command-hold")),
                (DisplayMode.ProductionUnits, 7) => (UnitCatalog.Name(UnitCatalog.Worker), "Q", UnitIcon(UnitCatalog.Worker)),
                (DisplayMode.ProductionUnits, 8) => (UnitCatalog.Name(UnitCatalog.Knight), "W", UnitIcon(UnitCatalog.Knight)),
                (DisplayMode.ProductionUnits, 9) => (UnitCatalog.Name(UnitCatalog.Archer), "E", UnitIcon(UnitCatalog.Archer)),
                (DisplayMode.ProductionUnits, 10) => (UnitCatalog.Name(UnitCatalog.Medic), "R", UnitIcon(UnitCatalog.Medic)),
                (DisplayMode.ProductionUnits, 4) => (UnitCatalog.Name(UnitCatalog.FlameAutomaton), "A", UnitIcon(UnitCatalog.FlameAutomaton)),
                (DisplayMode.ProductionUnits, 5) => (UnitCatalog.Name(UnitCatalog.SteamArtillery), "S", UnitIcon(UnitCatalog.SteamArtillery)),
                (DisplayMode.ProductionUpgrades, 7) => (Lang.T("HQ 업그레이드"), "Q", Icon("command-upgrade")),
                (DisplayMode.ProductionUpgrades, 8) => (Lang.T("공격력 연구"), "W", Icon("research-attack")),
                (DisplayMode.ProductionUpgrades, 9) => (Lang.T("체력 연구"), "E", Icon("research-armor")),
                (DisplayMode.ProductionUpgrades, 10) => (Lang.T("와이어 돌진"), "R", Icon("research-wire")),
                (DisplayMode.ProductionUpgrades, 4) => (Lang.T("아이템 할인"), "A", Icon("research-discount")),
                (DisplayMode.ProductionUpgrades, 5) => (Lang.F("{0} 강화", UnitCatalog.Name(UnitCatalog.Knight)), "S", UnitIcon(UnitCatalog.Knight)),
                (DisplayMode.ProductionUpgrades, 6) => (Lang.F("{0} 가속", UnitCatalog.Name(UnitCatalog.FlameAutomaton)), "D", UnitIcon(UnitCatalog.FlameAutomaton)),
                (DisplayMode.ProductionZones, 7) => (ZoneName(ZoneKind.Store), "Q", Icon("zone-store")),
                (DisplayMode.ProductionZones, 8) => (ZoneName(ZoneKind.Gather), "W", Icon("zone-gather")),
                (DisplayMode.ProductionZones, 9) => (ZoneName(BuildingPlacement.EraseZones), "E", Icon("zone-erase")),
                (DisplayMode.Workers, 1) => (Lang.T("1티어 건설"), "Z", Icon("command-build")),
                (DisplayMode.Workers, 2) => (Lang.T("2티어 건설"), "X", Icon("command-build-advanced")),
                (DisplayMode.Workers or DisplayMode.ProductionUnits, 11) => (Lang.T("쉬는 노동자 채집"), "`", Icon("command-gather-idle")),
                (DisplayMode.Workers or DisplayMode.ProductionBuild, 12) => (Lang.T("작업 취소"), "V", Icon("command-cancel-job")),
                (DisplayMode.BuildTierOne or DisplayMode.BuildTierTwo, 3) => (Lang.T("뒤로"), "C", Icon("command-back")),
                (DisplayMode.BuildTierOne or DisplayMode.BuildTierTwo or DisplayMode.ProductionBuild, int number) when BuildingCatalog.IsPlayerBuildable(BuildingTypeForSlot(next, number)) =>
                    (BuildingCatalog.Name(BuildingTypeForSlot(next, number)), CellKey(number), BuildingIcon(BuildingTypeForSlot(next, number))),
                (DisplayMode.BuildTierOne or DisplayMode.ProductionBuild, 8) => (Lang.T("다듬기"), "W", Icon("command-road")),
                (DisplayMode.TownHall, 7) => (UnitCatalog.Name(UnitCatalog.Worker), "Q", UnitIcon(UnitCatalog.Worker)),
                (DisplayMode.TownHall, 1) => (Lang.T("업그레이드"), "Z", Icon("command-upgrade")),
                (DisplayMode.Barracks, 7) => (UnitCatalog.Name(UnitCatalog.Knight), "Q", UnitIcon(UnitCatalog.Knight)),
                (DisplayMode.Barracks, 8) => (UnitCatalog.Name(UnitCatalog.Archer), "W", UnitIcon(UnitCatalog.Archer)),
                (DisplayMode.Barracks, 9) => (UnitCatalog.Name(UnitCatalog.Medic), "E", UnitIcon(UnitCatalog.Medic)),
                (DisplayMode.Workshop, 7) => (UnitCatalog.Name(UnitCatalog.FlameAutomaton), "Q", UnitIcon(UnitCatalog.FlameAutomaton)),
                (DisplayMode.Workshop, 8) => (UnitCatalog.Name(UnitCatalog.SteamArtillery), "W", UnitIcon(UnitCatalog.SteamArtillery)),
                (DisplayMode.Forge, 7) => (Lang.T("공격력 연구"), "Q", Icon("research-attack")),
                (DisplayMode.Forge, 8) => (Lang.T("체력 연구"), "W", Icon("research-armor")),
                (DisplayMode.Forge, 9) => (Lang.F("{0} 강화", UnitCatalog.Name(UnitCatalog.Knight)), "E", UnitIcon(UnitCatalog.Knight)),
                (DisplayMode.ResearchLab, 7) => (Lang.T("와이어 돌진"), "Q", Icon("research-wire")),
                (DisplayMode.ResearchLab, 8) => (Lang.T("아이템 할인"), "W", Icon("research-discount")),
                (DisplayMode.ResearchLab, 9) => (Lang.F("{0} 가속", UnitCatalog.Name(UnitCatalog.FlameAutomaton)), "E", UnitIcon(UnitCatalog.FlameAutomaton)),
                (DisplayMode.Tunnel, 7) => (Lang.T("출구 설치"), "Q", BuildingIcon(BuildingCatalog.Tunnel)),
                (DisplayMode.Pump, 7) => (Lang.T("인원 늘리기"), "Q", Icon("command-staff-add")),
                (DisplayMode.Pump, 8) => (Lang.T("인원 줄이기"), "W", Icon("command-staff-remove")),
                (DisplayMode.Construction, 3) => (Lang.T("건설 취소"), "Esc", Icon("command-cancel")),
                _ => ("", "", null)
            };
            _slots[i].Set(name, key, icon);
        }
        if (next is DisplayMode.Units or DisplayMode.Workers)
        {
            Slot(4).Detail = Lang.T("A: 공격 사거리 표시 · 적 클릭: 공격 · 지형 클릭: 공격 이동 · Esc: 취소");
            Slot(5).Detail = Lang.T("현재 작업 중단 · 주변 적을 추격하고 제자리로 복귀");
            Slot(6).Detail = Lang.T("현재 작업 중단 · 자리를 지키며 사거리 안의 적만 공격");
        }
        if (next == DisplayMode.ProductionZones)
            foreach (ZoneKind kind in ZoneTools) Slot(ZoneSlot(kind)).Detail = ZoneDetail(kind);
        if (BoardPanel(next) || next is DisplayMode.ProductionBuild or DisplayMode.ProductionUnits)
        {
            string who = next == DisplayMode.Workers ? Lang.T("고른 노동자가 맡음") : Lang.T("가장 가까운 노동자가 맡음");
            if (next == DisplayMode.Workers)
            {
                Slot(1).Detail = BuildingList(BuildingCatalog.OilDerrick, BuildingCatalog.Tower,
                    BuildingCatalog.Barracks, BuildingCatalog.Forge) + " · " + Lang.T("다듬기") + " · " + who;
                Slot(2).Detail = BuildingList(BuildingCatalog.CoalDrill, BuildingCatalog.Tunnel, BuildingCatalog.Workshop, BuildingCatalog.ResearchLab) + " · " + who;
            }
            if (next != DisplayMode.ProductionUnits)
                Slot(12).Detail = Lang.T("아직 세우지 않은 부지나 다듬지 않은 땅을 눌러 취소 · 비용 전액 환불");
            if (next != DisplayMode.ProductionBuild)
                Slot(11).Detail = Lang.T("할 일 없이 서 있는 노동자 전부를 채집 구역의 가까운 나무로 보냄 · 건설·생산이 데려갈 수 있음");
        }
        RefreshProduction();
    }

    // 생산 패널 F4: Q 저장 · W 채집 · E 구역 지우기. 누르면 그 구역 도구를 쥐고(Main → BuildingPlacement.BeginZone),
    // 쥔 도구의 칸에는 '사용 중'을 띄웁니다. 같은 키를 다시 누르면 내려놓습니다.
    private static readonly ZoneKind[] ZoneTools = { ZoneKind.Store, ZoneKind.Gather, BuildingPlacement.EraseZones };
    private static int ZoneSlot(ZoneKind kind) => 7 + Array.IndexOf(ZoneTools, kind);
    // 지금 쥔 구역 도구(없으면 null). Main이 배치 도구를 넣어 줍니다.
    public Func<ZoneKind?> HeldZone;

    public static string ZoneName(ZoneKind kind) => kind switch
    {
        ZoneKind.Store => Lang.T("저장 구역"),
        ZoneKind.Gather => Lang.T("채집 구역"),
        _ => Lang.T("구역 지우기"),
    };

    private static string ZoneDetail(ZoneKind kind) => kind switch
    {
        ZoneKind.Store => Lang.T("노동자가 자원 더미를 놓는 땅 · 나무 칸만 빼고 어디든 칠함 · 끌어서 지정, 구역 안에서 시작하면 해제"),
        ZoneKind.Gather => Lang.T("쉬는 노동자가 구역 안 나무를 스스로 캠 · 다 캔 나무는 사라짐 · 구역 안 나무는 황동색 테두리 · 끌어서 지정, 구역 안에서 시작하면 해제"),
        _ => Lang.T("끌어서 그 안의 저장·채집 구역을 모두 해제"),
    };

    private ZoneKind? _shownZone;

    public override void _Process(double delta)
    {
        if (_display == DisplayMode.ProductionZones && HeldZone?.Invoke() != _shownZone) RefreshProduction();
    }

    private void RefreshPanelZones()
    {
        ZoneKind? held = _shownZone = HeldZone?.Invoke();
        foreach (ZoneKind kind in ZoneTools) Slot(ZoneSlot(kind)).Status = held == kind ? Lang.T("사용 중") : "";
    }

    // The tier-one W cell where the supply house used to be paves roads (ROAD).
    private const int RoadSlot = 8;

    private void RefreshRoad(CommandSlot slot)
    {
        RoadDefinition? road = Buildings.RoadTerms;
        slot.Disabled = road == null;
        slot.Terms = road is RoadDefinition r ? new CommandTerms(r.Wood, r.Oil, r.Seconds) : null;
        slot.Heading = "";
        slot.Points = road is RoadDefinition d
            ? new[] { Lang.F("{0}×{0}칸 조각을 끌어서 선으로", d.PieceCells),
                Lang.T("조각마다 맡길 때 비용 지불 · 시작 전 취소하면 전액 환불 · 다듬은 땅에도 건물을 지을 수 있음") }
            : System.Array.Empty<string>();
        slot.Warning = road == null ? Lang.T("다듬기 정보 수신 대기") : "";
    }

    private static string BuildingList(params uint[] types) => string.Join(" · ", types.Select(BuildingCatalog.Name));

    // The key printed on each cell of the 4x3 grid, by slot number.
    private static string CellKey(int number) => number switch
    {
        7 => "Q", 8 => "W", 9 => "E", 10 => "R", 4 => "A", 5 => "S", 6 => "D", 11 => "F", 1 => "Z", 2 => "X", 3 => "C", 12 => "V", _ => ""
    };

    private static int CellOfKey(Key key) => key switch
    {
        Key.Q => 7, Key.W => 8, Key.E => 9, Key.R => 10, Key.A => 4, Key.S => 5, Key.D => 6, Key.F => 11,
        Key.Z => 1, Key.X => 2, Key.C => 3, Key.V => 12, _ => 0
    };

    // 시추탑·석탄 시추기: Q는 일할 노동자 하나 더, W는 하나 덜(PUMP_WORKERS). 아래 띠에 지금/목표 인원을 보여 줍니다.
    private void RefreshPumpStaff(Building pump)
    {
        PumpStaff? staff = pump.Staff;
        int wanted = staff?.Wanted ?? 0;
        Slot(7).Disabled = !Units.CanSetPumpStaff(pump, wanted + 1);
        Slot(8).Disabled = !Units.CanSetPumpStaff(pump, wanted - 1);
        string state = staff is PumpStaff s ? Lang.F("일하는 노동자 {0} / 목표 {1} (최대 {2})", s.Working, s.Wanted, s.Max) : Lang.T("인원 정보 수신 대기");
        string role = pump.BuildingType == BuildingCatalog.OilDerrick ? Lang.T("기름") : Lang.T("목재");
        string who = Units.CommanderControl ? "" : Lang.T("지휘관만 인원을 정할 수 있습니다") + "\n";
        Slot(7).Status = Slot(8).Status = staff is PumpStaff shown ? $"{shown.Working}/{shown.Wanted}" : "";
        Slot(7).Detail = who + state + "\n" + Lang.F("쉬는 노동자(없으면 벌목 중인 노동자)를 보내 {0} 채집", role);
        Slot(8).Detail = who + state + "\n" + Lang.T("작업판이 보낸 노동자부터 짐을 반납한 뒤 벌목으로 돌려보냅니다");
    }

    private void RefreshProduction()
    {
        UpdateProduction();
        foreach (CommandSlot slot in _slots) slot.Paint();
    }

    private void UpdateProduction()
    {
        if (CanProduce != _wasCommander)
        {
            RefreshPageTabs();
            _wasCommander = CanProduce; // 지휘관이 되면 아무것도 고르지 않았을 때 생산 패널로 시작합니다.
            bool want = _wasCommander && NothingSelected;
            if (ProductionView != want)
            {
                SetProductionView(want);
                return;
            }
        }
        if (_display == DisplayMode.ProductionUnits)
        {
            RefreshPanelTraining();
            return;
        }
        if (_display == DisplayMode.ProductionUpgrades)
        {
            RefreshPanelUpgrades();
            return;
        }
        if (_display == DisplayMode.ProductionZones)
        {
            RefreshPanelZones();
            return;
        }
        if (_display == DisplayMode.Units)
        {
            bool available = Units.HasSelectedArtillery;
            bool allowed = Units.TryGetSiegeToggle(out bool deploy, out string reason);
            if (!available) Slot(1).Set("");
            else Slot(1).Set(allowed ? deploy ? Lang.T("공성 전개") : Lang.T("전개 해제") : Lang.T("공성 전환"), "Z",
                Icon(allowed && !deploy ? "siege-pack" : "siege-deploy"));
            Slot(1).Disabled = !allowed;
            Slot(1).Detail = available ? reason ?? Lang.T("선택한 내 타설포만 전환 · 전환 중 이동·공격 불가") : "";
            return;
        }
        if (BuildMenu || _display == DisplayMode.ProductionBuild)
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_display is DisplayMode.BuildTierOne or DisplayMode.ProductionBuild && SlotNumbers[i] == RoadSlot) { RefreshRoad(_slots[i]); continue; }
                uint type = BuildingTypeForSlot(_display, SlotNumbers[i]);
                if (!BuildingCatalog.IsPlayerBuildable(type)) continue;
                string reason = Buildings.BuildingRequirementBlockReason(type);
                CommandSlot slot = _slots[i];
                slot.Disabled = reason != null;
                BuildingDefinition? terms = Buildings.BuildingTerms(type);
                slot.Terms = terms is BuildingDefinition t ? new CommandTerms(t.Wood, t.Oil, t.Seconds) : null;
                (slot.Heading, slot.Points) = BuildingPoints(type);
                slot.Warning = reason ?? "";
            }
            return;
        }
        if (_display == DisplayMode.Construction)
        {
            Slot(3).Disabled = !Units.CanCancelConstruction(Buildings.SelectedBuilding);
            Slot(3).Detail = Lang.T("공사를 취소하고 지불 비용의 75% 반환 (소수점 버림)");
            return;
        }
        if (_display == DisplayMode.Forge)
        {
            RefreshResearch(Slot(7), Buildings.SelectedBuilding, true);
            RefreshResearch(Slot(8), Buildings.SelectedBuilding, false);
            RefreshKnightPlate(Slot(9), Buildings.SelectedBuilding);
            return;
        }
        if (_display == DisplayMode.ResearchLab)
        {
            RefreshKnightResearch(Slot(7), Buildings.SelectedBuilding);
            RefreshItemResearch(Slot(8), Buildings.SelectedBuilding);
            RefreshFlameResearch(Slot(9), Buildings.SelectedBuilding);
            return;
        }
        if (_display == DisplayMode.Pump)
        {
            RefreshPumpStaff(Buildings.SelectedBuilding);
            return;
        }
        if (_display == DisplayMode.Tunnel)
        {
            Building tunnel = Buildings.SelectedBuilding;
            bool linked = Buildings.TunnelPartner(tunnel) != null;
            Slot(7).Disabled = !Units.CanOpenTunnelExit(tunnel);
            Slot(7).Status = linked ? Lang.T("연결됨") : "";
            Slot(7).Detail = (linked ? Lang.T("이미 출구가 있습니다") + "\n" : !Units.CommanderControl ? Lang.T("지휘관만 출구를 낼 수 있습니다") + "\n" : "") +
                Lang.T("보이는 빈 땅에 출구를 바로 설치 (추가 비용 없음)\n한쪽이 무너지면 다른 쪽도 함께 무너짐");
            return;
        }
        if (_display is not (DisplayMode.TownHall or DisplayMode.Barracks or DisplayMode.Workshop)) return;
        Building producer = Buildings.SelectedBuilding;
        if (!GodotObject.IsInstanceValid(producer)) return;
        int count = producer.ProductionQueue.Count;
        bool canCancel = producer.ProductionJobs.Count > 0 && Units.CanCancelTraining(producer, producer.ProductionJobs[0].Id);
        if (canCancel) Slot(3).Set(Lang.T("생산 취소"), "Esc", Icon("command-cancel"));
        else Slot(3).Set("");
        Slot(3).Detail = canCancel ? Lang.T("현재 생산을 취소하고 지불 비용의 75% 반환 · 대기 항목은 정보 패널에서 클릭") : "";
        Slot(7).Disabled = count >= ProductionSnapshot.MaxQueue || Buildings.IsTownHallUpgrading(producer);
        string rallyHint = Lang.T("지형 우클릭: 랠리 지정 · 선택한 건물 우클릭: 랠리 해제");
        if (_display == DisplayMode.Workshop)
        {
            RefreshUnitTraining(Slot(7), producer, UnitCatalog.FlameAutomaton, rallyHint);
            RefreshUnitTraining(Slot(8), producer, UnitCatalog.SteamArtillery, rallyHint);
            return;
        }
        if (_display == DisplayMode.Barracks)
        {
            RefreshUnitTraining(Slot(7), producer, UnitCatalog.Knight, rallyHint);
            RefreshUnitTraining(Slot(8), producer, UnitCatalog.Archer, rallyHint);
            RefreshUnitTraining(Slot(9), producer, UnitCatalog.Medic, rallyHint);
            return;
        }
        Slot(7).Terms = TrainingTermsOf(UnitCatalog.Worker);
        Slot(7).Points = TrainingPoints(UnitCatalog.Worker);
        Slot(7).Detail = Lang.T("나무 우클릭: 새 노동자 자동 채집") + "\n" + rallyHint;
        if (_display == DisplayMode.TownHall)
        {
            RefreshTownHallUpgrade(Slot(1), producer, "Z");
            if (Buildings.IsTownHallUpgrading(producer)) Slot(7).Warning = Lang.T("HQ 업그레이드 중에는 노동자를 생산할 수 없습니다.");
        }
        ApplyUnitRequirement(Slot(7), UnitCatalog.Worker);
    }

    // HQ 티어 업그레이드(팀 전체). HQ를 고른 패널(Z)과 생산 패널 F3(Q)이 같이 씁니다.
    private void RefreshTownHallUpgrade(CommandSlot upgrade, Building hall, string key)
    {
        var state = Buildings.TeamTier(Units.LocalTeam);
        string reason = Units.ForPanelBuilding(hall, () => Units.TownHallUpgradeBlockReason(hall));
        if (state.TopTier) upgrade.Set(Lang.F("{0}티어", state.Tier), key == "Z" ? "" : key, Icon("command-upgrade"));
        else upgrade.Set(Lang.F("{0}티어 업그레이드", state.Upgrading ? state.TargetTier : state.Tier + 1), key, Icon("command-upgrade"));
        upgrade.Status = state.Upgrading ? Lang.F("{0:0}초", state.Remaining) : state.TopTier ? Lang.T("최고 단계") : "";
        upgrade.Disabled = reason != null;
        upgrade.Terms = state.HasUpgradeTerms && !state.TopTier ? new CommandTerms(state.NextWood, state.NextOil, state.NextSeconds) : null;
        upgrade.Points = state.TopTier ? Array.Empty<string>() :
            new[] { Lang.T("HQ·요새·감시탑 최대 체력과 공격력: 기본값의 +20%"), Lang.T("팀의 다음 티어 영웅 장비 해금") };
        upgrade.Detail = state.TopTier ? Lang.T("최고 단계") : "";
        upgrade.Warning = state.TopTier ? "" : reason ?? "";
    }

    // 생산 패널 F3: 건물을 고르지 않아도 쓸 수 있는 우리 건물(ID 순)로 업그레이드·연구합니다.
    private Building PanelHall() => Units.PanelPick(BuildingCatalog.TownHall, Units.TownHallUpgradeBlockReason);
    private Building PanelForge(bool attack) => Units.PanelPick(BuildingCatalog.Forge, forge => Units.ArmyUpgradeBlockReason(forge, attack));
    private Building PanelPlateForge() => Units.PanelPick(BuildingCatalog.Forge, Units.KnightPlateBlockReason);
    private Building PanelLab(bool knight) => Units.PanelPick(BuildingCatalog.ResearchLab,
        lab => knight ? Units.KnightResearchBlockReason(lab) : Units.ItemResearchBlockReason(lab));
    private Building PanelFlameLab() => Units.PanelPick(BuildingCatalog.ResearchLab, Units.FlameResearchBlockReason);

    private void RefreshPanelUpgrades()
    {
        string hint = Lang.T("쓸 수 있는 우리 건물에서 진행 · 건물을 골라 직접 할 수도 있음");
        if (PanelHall() is Building hall) RefreshTownHallUpgrade(Slot(7), hall, "Q");
        else Missing(Slot(7), BuildingCatalog.TownHall);
        for (int i = 0; i < 2; i++)
        {
            bool attack = i == 0;
            CommandSlot slot = Slot(attack ? 8 : 9);
            if (PanelForge(attack) is Building forge) Units.ForPanelBuilding(forge, () => { RefreshResearch(slot, forge, attack); return 0; });
            else Missing(slot, BuildingCatalog.Forge);
        }
        if (PanelLab(true) is Building knightLab) Units.ForPanelBuilding(knightLab, () => { RefreshKnightResearch(Slot(10), knightLab); return 0; });
        else Missing(Slot(10), BuildingCatalog.ResearchLab);
        if (PanelLab(false) is Building itemLab) Units.ForPanelBuilding(itemLab, () => { RefreshItemResearch(Slot(4), itemLab); return 0; });
        else Missing(Slot(4), BuildingCatalog.ResearchLab);
        if (PanelPlateForge() is Building plateForge) Units.ForPanelBuilding(plateForge, () => { RefreshKnightPlate(Slot(5), plateForge); return 0; });
        else Missing(Slot(5), BuildingCatalog.Forge);
        if (PanelFlameLab() is Building flameLab) Units.ForPanelBuilding(flameLab, () => { RefreshFlameResearch(Slot(6), flameLab); return 0; });
        else Missing(Slot(6), BuildingCatalog.ResearchLab);
        foreach (int number in new[] { 7, 8, 9, 10, 4, 5, 6 }) Slot(number).Detail = hint;
    }

    private static void Missing(CommandSlot slot, uint building)
    {
        slot.Disabled = true;
        slot.Status = "";
        slot.Terms = null;
        slot.Points = Array.Empty<string>();
        slot.Warning = Lang.F("{0} 필요", BuildingCatalog.Name(building));
    }

    private void RequestPanelUpgrade(int number)
    {
        switch (number)
        {
            case 7 when PanelHall() is Building hall: Units.ForPanelBuilding(hall, () => { Units.RequestUpgradeTownHall(hall); return 0; }); break;
            case 8 or 9 when PanelForge(number == 8) is Building forge:
                Units.ForPanelBuilding(forge, () => { Units.RequestUpgradeArmy(number == 8, forge); return 0; }); break;
            case 10 when PanelLab(true) is Building lab: Units.ForPanelBuilding(lab, () => { Units.RequestKnightResearch(lab); return 0; }); break;
            case 4 when PanelLab(false) is Building lab: Units.ForPanelBuilding(lab, () => { Units.RequestItemDiscountResearch(lab); return 0; }); break;
            case 5 when PanelPlateForge() is Building forge: Units.ForPanelBuilding(forge, () => { Units.RequestKnightPlateResearch(forge); return 0; }); break;
            case 6 when PanelFlameLab() is Building lab: Units.ForPanelBuilding(lab, () => { Units.RequestFlameBoostResearch(lab); return 0; }); break;
        }
    }

    // Barracks and workshop buttons: costs, time and the worker come from the server's TRAIN_DEF.
    private void RefreshUnitTraining(CommandSlot slot, Building producer, uint type, string rallyHint)
    {
        string reason = !Units.CommanderControl || Units.Spectating ? Lang.T("지휘관만 생산할 수 있습니다") :
            producer.ProductionQueue.Count >= ProductionSnapshot.MaxQueue ? Lang.T("생산 대기열 가득 참") :
            Buildings.UnitRequirementBlockReason(type) ?? Buildings.TrainingTermsBlockReason(producer, type);
        slot.Disabled = reason != null;
        slot.Terms = TrainingTermsOf(type);
        slot.Points = TrainingPoints(type);
        slot.Detail = rallyHint;
        slot.Warning = reason ?? "";
    }

    // Units whose time or price grows with headcount show the server's current terms (TRAIN_TIME) once they have arrived.
    private CommandTerms? TrainingTermsOf(uint type)
    {
        if (Buildings.TrainingTerms(type) is not TrainingDefinition d) return null;
        TrainingTime? now = Buildings.TrainingTimeNow(type);
        return new CommandTerms(Buildings.TrainingWoodNow(type) ?? d.Wood, d.Oil,
            d.PerHeadSeconds > 0 && now is TrainingTime t ? t.Seconds : d.Seconds, d.Workers);
    }

    // What the unit does, then how its time works: workers take longer the more workers and army units the
    // commander has; army units come out as soon as the workers and their loads are in, and the building then rests.
    private string[] TrainingPoints(uint type)
    {
        var points = new List<string>(UnitPoints(type));
        if (Buildings.TrainingTerms(type) is not TrainingDefinition d) return points.ToArray();
        if (d.Workers > 1)
            points.Add(Lang.F("노동자 {0}명이 함께 조종", d.Workers));
        if (d.PerHeadSeconds > 0)
            points.Add(Buildings.TrainingTimeNow(type) is TrainingTime now
                ? Lang.F("노동자·병력 1명당 +{0:0.##}초 (지금 {1}명)", d.PerHeadSeconds, now.Headcount)
                : Lang.F("노동자·병력 1명당 +{0:0.##}초", d.PerHeadSeconds));
        if (d.PerWorkerWood > 0)
            points.Add(Lang.F("노동자 1명당 목재 +{0:N0}", d.PerWorkerWood));
        if (d.RestSeconds > 0)
            points.Add(Lang.F("노동자와 자원이 오면 바로 변신 · 건물 {0:0.##}초 재정비", d.RestSeconds));
        return points.ToArray();
    }

    // A few words on what each unit does, listed under its cost instead of a paragraph.
    private static string[] UnitPoints(uint type) => type switch
    {
        UnitCatalog.Worker => new[] { Lang.T("자원 채집"), Lang.T("건물 건설") },
        UnitCatalog.Knight => new[] { Lang.T("근접 보병"), Lang.T("와이어 돌진 연구 시 자동 돌진") },
        UnitCatalog.Archer => new[] { Lang.T("원거리 보병") },
        UnitCatalog.Medic => new[] { Lang.T("아군 치유 (마나 사용)"), Lang.T("공격도 함") },
        UnitCatalog.FlameAutomaton => new[] { Lang.T("전방 부채꼴 화염") },
        UnitCatalog.SteamArtillery => new[] { Lang.T("전개 시 장거리 범위 포격"), Lang.T("전개 중 이동 불가"), Lang.T("포격은 내 병력도 맞힘") },
        _ => Array.Empty<string>()
    };

    // The same for buildings: what it produces or researches, or what it is for.
    private static (string Heading, string[] Points) BuildingPoints(uint type) => type switch
    {
        BuildingCatalog.OilDerrick => ("", new[] { Lang.T("유전 지대에만 건설"), Lang.T("유전마다 1개") }),
        BuildingCatalog.Tower => ("", new[] { Lang.T("사거리 안 적 자동 공격") }),
        BuildingCatalog.Barracks => (Lang.T("생산 가능"), Produces(UnitCatalog.Knight, UnitCatalog.Archer, UnitCatalog.Medic)),
        BuildingCatalog.Forge => (Lang.T("연구"), new[] { Lang.T("공격력"), Lang.T("체력"), Lang.F("{0} 강화", UnitCatalog.Name(UnitCatalog.Knight)) }),
        BuildingCatalog.CoalDrill => ("", new[] { Lang.T("나무 없이 목재 채집") }),
        BuildingCatalog.Tunnel => ("", new[] { Lang.T("Q: 다른 곳에 출구 설치"), Lang.T("아군 땅굴 우클릭: 반대쪽으로 이동") }),
        BuildingCatalog.Workshop => (Lang.T("생산 가능"), Produces(UnitCatalog.FlameAutomaton, UnitCatalog.SteamArtillery)),
        BuildingCatalog.ResearchLab => (Lang.T("연구"), new[] { Lang.T("와이어 돌진"), Lang.T("아이템 할인") }),
        _ => ("", Array.Empty<string>())
    };

    private static string[] Produces(params uint[] units) => units.Select(type => $"{UnitCatalog.Name(type)} · {UnitRole(type)}").ToArray();

    private static string UnitRole(uint type) => type switch
    {
        UnitCatalog.Knight => Lang.T("근접"),
        UnitCatalog.Archer => Lang.T("원거리"),
        UnitCatalog.Medic => Lang.T("치유"),
        UnitCatalog.FlameAutomaton => Lang.T("화염"),
        UnitCatalog.SteamArtillery => Lang.T("포격"),
        _ => ""
    };

    // Terms and progress come from ARMY_UPGRADE; the client copies no research numbers.
    private void RefreshResearch(CommandSlot slot, Building forge, bool attack)
    {
        if (!GodotObject.IsInstanceValid(forge)) return;
        var state = Buildings.ArmyUpgrade(forge.SideId);
        var research = state.Research(attack);
        int level = state.Level(attack);
        string name = attack ? Lang.T("공격력") : Lang.T("체력");
        string reason = Units.ArmyUpgradeBlockReason(forge, attack);
        slot.Disabled = reason != null;
        slot.Status = research.Researching ? Lang.F("{0}단계 {1}초", research.TargetLevel, research.Remaining) :
            state.MaxLevel > 0 && level >= state.MaxLevel ? Lang.T("최고 단계") : Lang.F("{0}단계", level + 1);
        slot.Terms = research.NextSeconds > 0 ? new CommandTerms(research.NextWood, research.NextOil, research.NextSeconds) : null;
        var minionGains = new List<string>();
        foreach (var step in Buildings.MinionUpgradeSteps)
            minionGains.Add($"{MinionShortName(step.UnitType)} +{(attack ? step.Attack : step.Hp):0.##}");
        var points = new List<string>();
        if (minionGains.Count > 0) points.Add(Lang.F("미니언 {0} 단계당 {1}", name, string.Join(" · ", minionGains)));
        points.Add(Lang.F("병력 기본 {0} +{1}% (노동자·영웅 제외) · 현재 {2}/{3}단계", name, state.StepPercent, level, state.MaxLevel));
        slot.Points = points.ToArray();
        slot.Warning = reason ?? "";
    }

    private static string MinionShortName(uint type) => type switch
    {
        UnitCatalog.MinionMelee => Lang.T("근접"),
        UnitCatalog.MinionRanged => Lang.T("원거리"),
        UnitCatalog.MinionHealer => Lang.T("치유"),
        UnitCatalog.MinionFurnace => Lang.T("화로"),
        UnitCatalog.MinionWarden => Lang.T("호위"),
        UnitCatalog.MinionArc => Lang.T("전격"),
        _ => UnitCatalog.Name(type)
    };

    private void ApplyUnitRequirement(CommandSlot slot, uint type)
    {
        if (Buildings.UnitRequirementBlockReason(type) is not string reason) return;
        slot.Disabled = true;
        slot.Warning = slot.Warning.Length > 0 ? reason + "\n" + slot.Warning : reason;
    }

    private void RefreshKnightResearch(CommandSlot slot, Building lab)
    {
        if (!GodotObject.IsInstanceValid(lab)) return;
        string reason = Units.KnightResearchBlockReason(lab);
        slot.Disabled = reason != null;
        var state = Buildings.KnightResearch(lab.SideId);
        slot.Status = state is { Unlocked: true } ? Lang.T("완료") : state is { Researching: true } research ? Lang.F("{0:0}초", research.Remaining) : "";
        slot.Terms = state is KnightResearchSnapshot s ? new CommandTerms(s.Wood, s.Oil, s.ResearchSeconds) : null;
        slot.Points = state is KnightResearchSnapshot known ? KnightResearchDescription(known).Split('\n') : Array.Empty<string>();
        slot.Warning = reason ?? "";
    }

    private void RefreshItemResearch(CommandSlot slot, Building lab)
    {
        if (!GodotObject.IsInstanceValid(lab)) return;
        string reason = Units.ItemResearchBlockReason(lab);
        slot.Disabled = reason != null;
        var state = Buildings.ItemResearch(lab.SideId);
        slot.Status = state is { Unlocked: true } ? Lang.T("완료") : state is { Researching: true } research ? Lang.F("{0:0}초", research.Remaining) : "";
        slot.Terms = state is ItemResearchSnapshot s ? new CommandTerms(s.Wood, s.Oil, s.ResearchSeconds) : null;
        slot.Points = state is ItemResearchSnapshot known ? ItemResearchDescription(known).Split('\n') : Array.Empty<string>();
        slot.Warning = reason ?? "";
    }

    // Terms and progress come from FLAME_RESEARCH; the faster speed itself arrives in STATS.
    private void RefreshFlameResearch(CommandSlot slot, Building lab)
    {
        if (!GodotObject.IsInstanceValid(lab)) return;
        string reason = Units.FlameResearchBlockReason(lab);
        slot.Disabled = reason != null;
        var state = Buildings.FlameResearch(lab.SideId);
        slot.Status = state is { Unlocked: true } ? Lang.T("완료") : state is { Researching: true } research ? Lang.F("{0:0}초", research.Remaining) : "";
        slot.Terms = state is FlameResearchSnapshot s ? new CommandTerms(s.Wood, s.Oil, s.ResearchSeconds) : null;
        slot.Points = state is FlameResearchSnapshot known ? FlameResearchDescription(known).Split('\n') : Array.Empty<string>();
        slot.Warning = reason ?? "";
    }

    public static string FlameResearchDescription(FlameResearchSnapshot state) =>
        Lang.F("아군 {0} 이동 속도 +{1}%", UnitCatalog.Name(UnitCatalog.FlameAutomaton), state.Percent) + "\n" +
        Lang.T("한 번만 연구 · 이후 생산한 병력에도 적용 · 기술연구소를 잃어도 유지");

    // Terms and progress come from KNIGHT_PLATE; the client copies no research numbers.
    private void RefreshKnightPlate(CommandSlot slot, Building forge)
    {
        if (!GodotObject.IsInstanceValid(forge)) return;
        string reason = Units.KnightPlateBlockReason(forge);
        slot.Disabled = reason != null;
        var state = Buildings.KnightPlate(forge.SideId);
        slot.Status = state is { Unlocked: true } ? Lang.T("완료") : state is { Researching: true } research ? Lang.F("{0:0}초", research.Remaining) : "";
        slot.Terms = state is KnightPlateSnapshot s ? new CommandTerms(s.Wood, s.Oil, s.ResearchSeconds) : null;
        slot.Points = state is KnightPlateSnapshot known ? KnightPlateDescription(known).Split('\n') : Array.Empty<string>();
        slot.Warning = reason ?? "";
    }

    public static string KnightPlateDescription(KnightPlateSnapshot state) =>
        Lang.F("아군 {0} 최대 체력 +{1:0.##} · 방어력 +{2:0.##}", UnitCatalog.Name(UnitCatalog.Knight), state.Hp, state.Armor) + "\n" +
        Lang.T("한 번만 연구 · 이후 생산한 병력에도 적용 · 비허가 실험실을 잃어도 유지");

    public static string ItemResearchDescription(ItemResearchSnapshot state) =>
        Lang.F("우리 팀 영웅의 아이템 가격 {0}% 할인", state.Percent) + "\n" + Lang.T("연구가 끝나면 상점 가격에 바로 반영 · 기술연구소를 잃어도 유지");

    public static string KnightResearchDescription(KnightResearchSnapshot state) =>
        Lang.F("아군 {0} 전체에 자동 돌진 해금 · 이후 생산한 병력에도 적용", UnitCatalog.Name(UnitCatalog.Knight)) + "\n" +
        Lang.F("적 유닛 추격 중 {0:0.##}m 이내에서 자동 발동 · 이동 속도 +{1:0.##}% · 재사용 {2:0.##}초",
            state.TriggerRange, (state.SpeedMultiplier - 1) * 100, state.CooldownSeconds);

    private static uint BuildingTypeForSlot(DisplayMode menu, int number) => (menu, number) switch
    {
        (DisplayMode.BuildTierOne, 9) => BuildingCatalog.OilDerrick,
        (DisplayMode.BuildTierOne, 10) => BuildingCatalog.Tower,
        (DisplayMode.BuildTierOne, 4) => BuildingCatalog.Barracks,
        (DisplayMode.BuildTierOne, 5) => BuildingCatalog.Forge,
        (DisplayMode.BuildTierTwo, 7) => BuildingCatalog.CoalDrill,
        (DisplayMode.BuildTierTwo, 8) => BuildingCatalog.Tunnel,
        (DisplayMode.BuildTierTwo, 4) => BuildingCatalog.Workshop,
        (DisplayMode.BuildTierTwo, 5) => BuildingCatalog.ResearchLab,
        // 생산 패널 F2: 1티어 W 다듬기 · E 시추탑 · R 감시탑 · A 인력 사무소 · S 비허가 실험실(Q는 지운 브랜치 자리라 비움),
        // 2티어 D 공장 · F 기술연구소 · Z 석탄 시추기 · X 땅굴, V 작업 취소(C는 구역이 F4로 옮겨 비움)
        (DisplayMode.ProductionBuild, 9) => BuildingCatalog.OilDerrick,
        (DisplayMode.ProductionBuild, 10) => BuildingCatalog.Tower,
        (DisplayMode.ProductionBuild, 4) => BuildingCatalog.Barracks,
        (DisplayMode.ProductionBuild, 5) => BuildingCatalog.Forge,
        (DisplayMode.ProductionBuild, 6) => BuildingCatalog.Workshop,
        (DisplayMode.ProductionBuild, 11) => BuildingCatalog.ResearchLab,
        (DisplayMode.ProductionBuild, 1) => BuildingCatalog.CoalDrill,
        (DisplayMode.ProductionBuild, 2) => BuildingCatalog.Tunnel,
        _ => uint.MaxValue
    };

    private void RequestSlot(int number)
    {
        RefreshSelection();
        int index = Array.IndexOf(SlotNumbers, number);
        if (index < 0 || _slots[index].Disabled) return;
        if (_display is DisplayMode.Units or DisplayMode.Workers && number is 4 or 5 or 6)
        {
            if (number == 4) AttackRequested?.Invoke();
            else if (number == 5) StopRequested?.Invoke();
            else HoldRequested?.Invoke();
        }
        else if (_display == DisplayMode.Construction && number == 3) Units.RequestCancelConstruction(Buildings.SelectedBuilding);
        else if (_display == DisplayMode.Units && number == 1)
        {
            SiegeRequested?.Invoke();
            Units.RequestSiegeToggle();
        }
        else if (_display is DisplayMode.TownHall or DisplayMode.Barracks or DisplayMode.Workshop && number == 3)
        {
            Building producer = Buildings.SelectedBuilding;
            if (producer.ProductionJobs.Count > 0) Units.RequestCancelTraining(producer, producer.ProductionJobs[0].Id);
        }
        else if (_display == DisplayMode.TownHall && number == 7) Units.RequestTrainWorker();
        else if (_display == DisplayMode.TownHall && number == 1) Units.RequestUpgradeTownHall();
        else if (_display == DisplayMode.Forge && number is 7 or 8) Units.RequestUpgradeArmy(number == 7);
        else if (_display == DisplayMode.Forge && number == 9) Units.RequestKnightPlateResearch();
        else if (_display == DisplayMode.ResearchLab && number == 7) Units.RequestKnightResearch();
        else if (_display == DisplayMode.ResearchLab && number == 8) Units.RequestItemDiscountResearch();
        else if (_display == DisplayMode.ResearchLab && number == 9) Units.RequestFlameBoostResearch();
        else if (_display == DisplayMode.Tunnel && number == 7) TunnelExitRequested?.Invoke(Buildings.SelectedBuilding);
        else if (_display == DisplayMode.Pump && number is 7 or 8 && Buildings.SelectedBuilding.Staff is PumpStaff staff)
            Units.RequestPumpStaff(Buildings.SelectedBuilding, staff.Wanted + (number == 7 ? 1 : -1));
        else if (_display == DisplayMode.ProductionUnits && PanelUnit(number) is uint unit) Units.RequestPanelTrain(unit);
        else if (_display == DisplayMode.ProductionUnits && number == 11) GatherIdleRequested?.Invoke();
        else if (_display == DisplayMode.ProductionUpgrades) RequestPanelUpgrade(number);
        else if (_display == DisplayMode.ProductionZones && number is >= 7 and <= 10) ZoneRequested?.Invoke(ZoneTools[number - 7]);
        else if (_display == DisplayMode.ProductionBuild && number == 12) JobCancelRequested?.Invoke();
        else if (_display == DisplayMode.ProductionBuild && number == RoadSlot) { if (Buildings.RoadTerms != null) RoadRequested?.Invoke(); }
        else if (_display == DisplayMode.ProductionBuild && BuildingCatalog.IsPlayerBuildable(BuildingTypeForSlot(_display, number)))
            BuildRequested?.Invoke(BuildingTypeForSlot(_display, number));
        else if (_display == DisplayMode.Barracks && number is 7 or 8 or 9)
            Units.RequestTrain(number == 7 ? UnitCatalog.Knight : number == 8 ? UnitCatalog.Archer : UnitCatalog.Medic);
        else if (_display == DisplayMode.Workshop && number is 7 or 8)
            Units.RequestTrain(number == 7 ? UnitCatalog.FlameAutomaton : UnitCatalog.SteamArtillery);
        else if (BoardPanel(_display) && number == 11) GatherIdleRequested?.Invoke();
        else if (BoardPanel(_display) && number == 12) JobCancelRequested?.Invoke();
        else if (BoardPanel(_display) && number is 1 or 2)
        {
            SetMenuOpen(number);
            RefreshSelection();
            BuildMenuOpened?.Invoke();
        }
        else if (BuildMenu)
        {
            if (number == 3) { CancelMenu(); return; }
            if (_display == DisplayMode.BuildTierOne && number == RoadSlot)
            {
                if (Buildings.RoadTerms == null) return;
                CancelMenu();
                RoadRequested?.Invoke();
                return;
            }
            uint type = BuildingTypeForSlot(_display, number);
            if (!BuildingCatalog.IsPlayerBuildable(type)) return;
            // 배치 모드로 들어가기 전에 기본 패널로 돌아갑니다.
            CancelMenu();
            BuildRequested?.Invoke(type);
        }
    }

    public bool TryHandleShortcut(InputEvent @event)
    {
        if (@event is not InputEventKey key) return false;
        Key code = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
        if (!key.Pressed) return _heldMenuKeys.Remove(code);
        // 건물 선택 직후 키 반복으로 A 공격이나 메뉴가 다시 실행되지 않도록 합니다.
        if (_heldMenuKeys.Contains(code)) return true;
        if (key.CtrlPressed || key.AltPressed || key.MetaPressed || key.ShiftPressed) return false;
        // ` 키: 지휘관의 쉬는 노동자를 모두 채집으로 보냅니다(어느 패널을 보든).
        if (code == Key.Quoteleft && CanProduce)
        {
            if (!key.Echo) GatherIdleRequested?.Invoke();
            return true;
        }
        // F1 생산 · F2 건물 · F3 업그레이드 · F4 구역: 고른 것이 있어도 그 쪽을 엽니다.
        if (code is Key.F1 or Key.F2 or Key.F3 or Key.F4 && CanProduce)
        {
            if (!key.Echo) SetProductionPage((ProductionPage)((int)(code - Key.F1) + 1));
            return true;
        }
        RefreshSelection();
        int cell = CellOfKey(code);
        int slot = code switch
        {
            Key.Escape when BuildMenu => 3,
            // A grid key runs the command on its cell when that command shows the key; the cancel moved to V shows Esc.
            _ when cell > 0 && Slot(cell).Hotkey == CellKey(cell) => cell,
            Key.Escape when _display is DisplayMode.Construction or DisplayMode.TownHall or DisplayMode.Barracks or DisplayMode.Workshop && !Slot(3).Disabled => 3,
            _ => 0
        };
        if (slot == 0) return false;
        if (!key.Echo)
        {
            _heldMenuKeys.Add(code);
            RequestSlot(slot);
        }
        return true;
    }

    // 키 놓기 입력은 UI가 소비하기 전에도 받아야 합니다.
    public void ObserveKeyRelease(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: false } key)
            _heldMenuKeys.Remove(key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode);
    }

    public bool CancelMenu()
    {
        if (_buildTier == 0) return false;
        SetMenuOpen(0);
        RefreshSelection();
        return true;
    }

    private void SetMenuOpen(int tier) => _buildTier = tier;

    // 유닛·건물을 고르는 입력(클릭·끌기·부대 호출)이 오면, 선택이 그대로여도 명령 패널로 바꿉니다.
    public void ShowSelectionCommands()
    {
        if (CanProduce && !NothingSelected) SetProductionView(false);
    }

    private void OnSelectionChanged()
    {
        SetMenuOpen(0);
        // 유닛·건물을 고르면 명령 패널로, 선택을 모두 풀면 생산 패널로 바뀝니다.
        if (CanProduce) SetProductionView(NothingSelected);
        RefreshSelection();
    }

    // 생산 패널의 유닛 칸: Q 노동자, W·E·R 인력 사무소, A·S 공장
    private static uint? PanelUnit(int number) => number switch
    {
        7 => UnitCatalog.Worker, 8 => UnitCatalog.Knight, 9 => UnitCatalog.Archer, 10 => UnitCatalog.Medic,
        4 => UnitCatalog.FlameAutomaton, 5 => UnitCatalog.SteamArtillery, _ => null
    };

    private void RefreshPanelTraining()
    {
        string rallyHint = Lang.T("지형 우클릭: 병력 공용 랠리 · 나무 우클릭이나 Ctrl+우클릭: 노동자 랠리");
        foreach (int number in new[] { 7, 8, 9, 10, 4, 5 })
        {
            uint type = PanelUnit(number).Value;
            CommandSlot slot = Slot(number);
            Building producer = Units.PanelProducer(type);
            string reason = Units.PanelTrainBlockReason(type, producer);
            slot.Disabled = reason != null;
            slot.Terms = TrainingTermsOf(type);
            slot.Points = TrainingPoints(type);
            int queued = Units.PanelQueued(type);
            slot.Status = queued > 0 ? Lang.F("대기 {0}", queued) : "";
            slot.Detail = Lang.T("대기열이 가장 짧은 건물에서 생산 · 건물을 골라 직접 생산할 수도 있음") + "\n" + rallyHint;
            slot.Warning = reason ?? "";
        }
    }

    private void OnFocusExited()
    {
        CancelMenu();
        _heldMenuKeys.Clear();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouse) AcceptEvent();
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(Units))
        {
            Units.SelectionChanged -= OnSelectionChanged;
            Units.CommandStateChanged -= RefreshProduction;
        }
        if (GodotObject.IsInstanceValid(Buildings))
        {
            Buildings.SelectionChanged -= OnSelectionChanged;
            Buildings.ProductionChanged -= RefreshProduction;
            Buildings.RequirementsChanged -= RefreshProduction;
            Buildings.TunnelLinkChanged -= RefreshProduction;
            Buildings.PumpStaffChanged -= RefreshProduction;
        }
        GetWindow().FocusExited -= OnFocusExited;
        if (GodotObject.IsInstanceValid(_pageTabs)) _pageTabs.QueueFree();
        SetMenuOpen(0);
        foreach (StyleBoxFlat style in _styles) style.Dispose();
        _styles.Clear();
    }
}
