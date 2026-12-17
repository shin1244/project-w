using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// 입력·통신과 각 관리자를 연결합니다. 개별 오브젝트의 상태는 관리자에게 맡깁니다.
public partial class Main : Node3D
{
    [Export] public UnitManager Units;
    [Export] public BuildingManager Buildings;
    [Export] public ResourceManager Resources;
    [Export] public MapWorld Map;
    [Export] public Label SyncStatus;
    [Export] public StockDisplay Stock;
    [Export] public FogOfWar Fog;
    [Export] public Minimap Minimap;
    [Export] public CommandPanel Commands;
    [Export] public BuildingPlacement Placement;
    [Export] public SelectionDetails Details;
    [Export] public HeroSkillPanel Skills;
    [Export] public UnitInfoPanel UnitInfo;
    [Export] public MinionPanel Minions;
    // 접속 요청값. 실제 역할과 진영은 서버의 WELCOME으로 확정한다.
    [Export] public PlayerRole RequestedRole { get; set; } = PlayerRole.Commander;
    [Export] public uint RequestedHeroType { get; set; } = UnitCatalog.HeroTest;
    public PlayerRole LocalRole { get; private set; }
    public uint? LocalHeroType { get; private set; }
    public MatchResultSnapshot Result { get; private set; }
    public TributeSnapshot Tribute { get; private set; }
    public HeroShopPanel Shop { get; private set; }
    public SpectatorPanel Spectator { get; private set; }
    public TeamFrame Teammates { get; private set; }
    // 자원 패널 아래 생산 대기·업그레이드 진행(지휘관), 선택 정보 위 부대 번호 줄
    public ProductionStatus ProductionQueue { get; private set; }
    public ArmyCountPanel ArmyCount { get; private set; }
    public ControlGroupBar Groups { get; private set; }
    public JobListPanel JobList { get; private set; }
    public IReadOnlyDictionary<uint,ItemCrateView> Crates => _crates;
    private readonly Dictionary<uint,ItemCrateView> _crates=new();
    public IReadOnlyDictionary<uint,GoldNuggetView> Nuggets => _nuggets;
    private readonly Dictionary<uint,GoldNuggetView> _nuggets=new();
    public IReadOnlyDictionary<uint,EtherSourceView> Ether => _ether;
    private readonly Dictionary<uint,EtherSourceView> _ether=new();
    // Teammates whose seat the AI plays while they are disconnected (server AWAY).
    public string AwayNotice => _awayNotice?.Visible == true ? _awayNotice.Text : null;
    private readonly HashSet<uint> _away = new();
    private Label _awayNotice;

    private NetClient _net;
    private MatchSession _matchSession;
    private PlayerInput _playerInput;
    private BattleGuide _battleGuide;
    private FirstMatchGuide _firstGuide;
    private Vector3? _guideHeroStart;
    private TributeEventView _tributeView;
    private TributeEventPanel _tributePanel;
    // Team signals (pings) on the battlefield and minimap (docs/signals.md).
    public TeamSignals Signals { get; private set; }
    public AttackAlerts Alerts { get; private set; }
    public PumpStaffBadges PumpBadges { get; private set; }
    private readonly Dictionary<uint, float> _lastHealth = new();
    private uint _serverTick;
    private bool _autoFrameStart, _startingViewPlaced;
    private readonly RangeIndicator _skillRange = new("SkillRangeRing", new Color(.22f, .95f, .78f, .95f));
    private readonly List<RangeIndicator> _attackRanges = new();

    public override void _Ready()
    {
        _autoFrameStart = true;
        if (SyncStatus != null) SyncStatus.Text = Lang.T("맵 확인 중…");
        SetPlayerRole(PlayerRole.None);
        if (Map.SyncError != null)
        {
            ShowStatus(Map.SyncError);
            return;
        }
        Fog?.Configure(Map);
        if (Buildings != null && Fog != null) Buildings.VisibilityCheck = Fog.IsBuildingVisible;
        if (Fog != null) Fog.GhostsChanged += () => Minimap?.Invalidate();
        // 블록 그래픽(설정): 로딩 화면이 띄운 실제 경기에서만. 검사 장면 안의 Main은 지금 모양 그대로다.
        if (Settings.Instance?.BlockLook == true && GetParent() == GetTree().Root) AddChild(new BlockLook { Name = "BlockLook" });
        // 경기 화면에서는 마우스가 창 밖으로 나가지 않아, 창 모드나 모니터가 여러 개여도 가장자리 카메라 이동이 끊기지 않는다.
        // 창이 포커스를 되찾거나 가두기가 풀린 것을 보면 다시 가두고, 경기를 나가면(로비·방) 풀어 준다 (docs/controls.md)
        AddChild(new MouseConfine { Name = "MouseConfine" });
        ConnectInput();
        Units.CommandRequested += SendCommand;
        Units.PositionsRendered += OnPositionsRendered;

        _net = GetNode<NetClient>("/root/Net");
        _net.MessageReceived += OnMessage;
        _net.ConnectionClosed += OnConnectionClosed;
        _matchSession = GetNodeOrNull<MatchSession>("/root/MatchSession");
        var match = _matchSession?.Match;
        if (match != null)
        {
            if (Spectator != null) Spectator.AIName = match.AI ?? "AI";
            RequestedRole = match.Role == "SPECTATOR" ? PlayerRole.Spectator : match.Role == "HERO" ? PlayerRole.Hero : PlayerRole.Commander;
            RequestedHeroType = match.Hero;
        }
        _net.ConnectToServer(match?.Host ?? "127.0.0.1", match?.Port ?? 7777);
    }

    private void ConnectInput()
    {
        _tributeView = new TributeEventView { Name = "TributeEvent" };
        AddChild(_tributeView);
        if (Units != null && Fog != null) Units.EffectVisibilityCheck = Fog.IsVisibleAt;
        if (Units != null) Units.EnemyPileAt = point => IsInstanceValid(Map) ? Map.EnemyPileAt(point, Units.LocalTeam) : 0;
        if (GetNodeOrNull<CanvasLayer>("SelectionUI") is CanvasLayer ui)
        {
            _battleGuide = new BattleGuide { Name = "BattleGuide" };
            ui.AddChild(_battleGuide);
            // Pipes and gears between the bottom panels, under every panel.
            var trim = new HudTrim { Name = "HudTrim", Panels = new Control[] { Minimap, Details, Commands, Minions, Skills, UnitInfo } };
            ui.AddChild(trim);
            ui.MoveChild(trim, 0);
            // Signal markers sort under the HUD panels by their own z index (TeamSignals); the feed and wheel stay on top.
            Signals = new TeamSignals { Camera = Units?.Camera, Minimap = Minimap };
            ui.AddChild(Signals);
            Alerts = new AttackAlerts { Camera = Units?.Camera };
            Alerts.FocusRequested += MoveCameraFromMinimap;
            ui.AddChild(Alerts);
            if (Minimap != null) Minimap.Signals = Signals;
            _firstGuide = new FirstMatchGuide { StepDone = FirstGuideStepDone };
            ui.AddChild(_firstGuide);
            _awayNotice = new Label { Name = "AwayNotice", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore,
                HorizontalAlignment = HorizontalAlignment.Center };
            _awayNotice.AddThemeFontSizeOverride("font_size", 12);
            _awayNotice.AddThemeColorOverride("font_color", Hud.Warning);
            _awayNotice.AddThemeColorOverride("font_outline_color", Hud.Outline);
            _awayNotice.AddThemeConstantOverride("outline_size", 3);
            ui.AddChild(_awayNotice);
            _awayNotice.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
            // 팀 레벨 명판·경험치 실린더(BattleGuide)와 그 아래 마석 띠(TributeEventPanel) 밑에 둔다. 둘과 겹치면 글자가 실린더에 묻힌다.
            _awayNotice.OffsetLeft = -220; _awayNotice.OffsetRight = 220; _awayNotice.OffsetTop = 120; _awayNotice.OffsetBottom = 138;
            _tributePanel = new TributeEventPanel { Name = "TributeEventPanel" };
            ui.AddChild(_tributePanel);
            Signals.Banner = _tributePanel;
            Shop=new HeroShopPanel { Name="HeroShop" };
            ui.AddChild(Shop);
            Shop.CommandRequested+=SendCommand;
            Shop.RecallRequested+=RequestRecall;
            Shop.EscortReleaseRequested+=RequestEscortRelease;
            Spectator = new SpectatorPanel { Name = "SpectatorPanel", Units = Units, Map = Map, Visible = false };
            ui.AddChild(Spectator);
            Teammates = new TeamFrame { Name = "TeamFrame" };
            ui.AddChild(Teammates);
            JobList = new JobListPanel { Buildings = Buildings, Units = Units, Map = Map };
            ui.AddChild(JobList);
            JobList.FocusRequested += FocusJob;
            ProductionQueue = new ProductionStatus { Units = Units, Buildings = Buildings };
            ui.AddChild(ProductionQueue);
            ArmyCount = new ArmyCountPanel { Units = Units };
            ui.AddChild(ArmyCount);
            Groups = new ControlGroupBar { Units = Units, AttachedPanel = Details };
            ui.AddChild(Groups);
            Groups.GroupRequested += (number, focus) => HandleControlGroup(number, false, focus);
            if (_firstGuide != null) _firstGuide.Above = ProductionQueue;
            // 시추탑·석탄 시추기 위 인원 [-] [N] [+]. 전장 표식이라 HUD 판 아래에 둡니다(가린 곳은 숨김).
            PumpBadges = new PumpStaffBadges { Camera = Units?.Camera, Buildings = Buildings, Units = Units, Cover = Alerts };
            ui.AddChild(PumpBadges);
            ui.MoveChild(PumpBadges, 1);
            // Edge arrows keep off every match panel; a hit under a panel counts as off screen (docs/controls.md).
            Alerts.Panels = new Control[] { Stock, Minimap, Details, Commands, Commands?.PageTabs, Skills, UnitInfo, Minions, _battleGuide, _tributePanel,
                _firstGuide, Shop, Spectator, Teammates, JobList, ProductionQueue, ArmyCount, Groups }.Where(panel => panel != null).ToArray();
            // One look for every match panel (docs/hud-style.md); panels that set their own theme keep it.
            var hudTheme = GD.Load<Theme>("res://ui/HudTheme.tres");
            foreach (Node child in ui.GetChildren())
                if (child is Control control && control.Theme == null) control.Theme = hudTheme;
        }
        _playerInput = GetNode<PlayerInput>("PlayerInput");
        _playerInput.Minions = Minions;
        _playerInput.UnitClicked += SelectUnit;
        _playerInput.BuildingClicked += SelectBuilding;
        _playerInput.ResourceClicked += SelectResource;
        _playerInput.SelectionCleared += ClearSelection;
        _playerInput.BoxSelectionRequested += SelectBox;
        _playerInput.ContextClicked += OnContextClicked;
        _playerInput.AttackTargetClicked += Units.RequestAttack;
        _playerInput.AttackGroundClicked += Units.RequestAttackMove;
        _playerInput.StopRequested += Units.RequestStop;
        _playerInput.HoldRequested += Units.RequestHold;
        _playerInput.SkillRequested += CastHeroSkill;
        if (Skills != null) Skills.UpgradeRequested += UpgradeHeroSkill;
        _playerInput.SkillTargetingChanged += ShowSkillRange;
        _playerInput.AttackTargetingChanged += OnAttackTargetingChanged;
        Units.SelectionChanged += RefreshAttackRanges;
        Units.SelectionChanged += DropResourceSelection;
        if (Buildings != null) Buildings.SelectionChanged += DropResourceSelection;
        _playerInput.ModifiedUnitSelectionRequested += ModifyUnitSelection;
        _playerInput.ModifiedBoxSelectionRequested += ModifyBoxSelection;
        _playerInput.ControlGroupRequested += HandleControlGroup;
        _playerInput.CameraHomeRequested += FocusHome;
        _playerInput.SignalRequested += RequestSignal;
        _playerInput.SignalWheelChanged += ShowSignalWheel;
        if (Commands != null)
        {
            Commands.BuildRequested += BeginPlacement;
            Commands.JobCancelRequested += BeginJobCancel;
            Commands.GatherIdleRequested += RequestGatherIdle;
            Commands.TunnelExitRequested += BeginTunnelExit;
            Commands.ProductionViewChanged += OnProductionViewChanged;
            Commands.ZoneRequested += BeginZonePlacement;
            Commands.HeldZone = () => Placement is { PlacingZone: true } ? Placement.ZoneTool : null;
        }
        if (Minions != null)
        {
            Minions.CommandRequested += SendMinionCommand;
            Minions.ViewChanged += OnMinionViewChanged;
        }
        if (Minimap != null)
        {
            Minimap.CameraMoveRequested += MoveCameraFromMinimap;
            Minimap.MoveRequested += _playerInput.QueueMinimapMove;
            Minimap.AttackRequested += _playerInput.QueueMinimapAttack;
            Minimap.AttackTargeting = () => _playerInput.IsAttackTargeting;
            Minimap.SignalRequested += RequestMinimapSignal;
        }
    }

    private void BeginPlacement(uint type)
    {
        _playerInput?.ResetInteraction();
        Placement?.Begin(type);
    }

    // 생산 패널 F4 쪽(Q 저장 · W 채집 · E 지우기)의 구역 도구를 집습니다. 쥔 도구와 같은 것을 다시 누르면 내려놓습니다.
    private void BeginZonePlacement(ZoneKind kind)
    {
        bool putDown = Placement?.PlacingZone == true && Placement.ZoneTool == kind;
        _playerInput?.ResetInteraction();
        if (!putDown) Placement?.BeginZone(kind);
    }

    private void BeginJobCancel()
    {
        _playerInput?.ResetInteraction();
        Placement?.BeginJobCancel();
    }

    private void RequestGatherIdle()
    {
        if (Units.RequestGatherIdle()) Placement?.Notice(Lang.T("쉬는 노동자를 채집 구역으로 보냈습니다."), false);
    }

    private void BeginTunnelExit(Building tunnel)
    {
        _playerInput?.ResetInteraction();
        Placement?.BeginTunnelExit(tunnel);
    }

    private void SendMinionCommand(string command)
    {
        if (LocalRole == PlayerRole.Commander) SendCommand(command);
    }

    // 생산 패널에서는 우클릭이 랠리 지정입니다: 지형은 병력 공용 랠리, 나무나 Ctrl+우클릭은 노동자 랠리.
    private void OnContextClicked(Node3D target, Vector3 point)
    {
        if (Commands is { ProductionView: true })
            Units.RequestProductionRally(target, point, Input.IsKeyPressed(Key.Ctrl));
        else
            Units.RequestContextOrder(target, point);
    }

    // 명령 패널이 지휘관 쪽(F1~F4)을 보는 동안 랠리 선·작업 목록을 보이고, 건설은 작업판(노동자 ID 없이)으로 보냅니다.
    private void OnProductionViewChanged(bool on)
    {
        Buildings?.SetRallyOverview(on);
        if (Placement != null) Placement.BoardWork = on;
        if (JobList != null) JobList.Shown = on;
    }

    // 미니언 배치(TAB)는 선택 정보 패널 자리에 열립니다. 명령 패널과는 따로 움직입니다.
    private void OnMinionViewChanged(bool showMinions)
    {
        if (Groups != null) Groups.AttachedPanel = showMinions ? Minions : Details;
        if (Details != null) Details.Visible = LocalRole == PlayerRole.Spectator || LocalRole == PlayerRole.Commander && !showMinions;
        _playerInput?.ResetInteraction();
        Placement?.Cancel();
        Commands?.CancelMenu();
    }

    // 유닛·건물을 고르는 입력: 명령 패널은 그 명령으로 돌아오고, 열려 있던 미니언 배치는 닫혀 선택 정보가 보입니다.
    private void OnSelectionMade()
    {
        Commands?.ShowSelectionCommands();
        if (Units.SelectedUnitIds.Count > 0 || Buildings?.SelectedBuilding != null) Minions?.SetView(false);
    }

    private void ModifyUnitSelection(Unit unit, bool shift, bool sameType)
    {
        if (LocalRole == PlayerRole.Hero) { UnitInfo?.Inspect(unit); return; }
        if (!Units.CanControl(unit))
        {
            // 정보 확인은 일반 클릭으로만 전환하고 Shift 선택은 기존 부대를 유지합니다.
            if (!shift) SelectUnit(unit);
            return;
        }
        Buildings?.ClearSelection();
        if (sameType) Units.SelectSameTypeOnScreen(unit, shift);
        else Units.ToggleSelection(unit);
        OnSelectionMade();
    }

    private void ModifyBoxSelection(Rect2 rect)
    {
        if (LocalRole == PlayerRole.Hero) { UnitInfo?.Clear(); return; }
        Units.SelectBoxWithMode(rect, true);
        if (Units.SelectedUnitIds.Count > 0) Buildings?.ClearSelection();
        OnSelectionMade();
    }

    private void HandleControlGroup(int number, bool save, bool focus)
    {
        if (save) { Units.SaveControlGroup(number); Groups?.Refresh(); return; }
        if (!Units.RecallControlGroup(number)) return;
        Buildings?.ClearSelection();
        OnSelectionMade();
        if (focus && Units.TryGetSelectionCenter(out Vector3 center)) CameraNavigation.FocusGround(Units.Camera, center);
    }

    private void FocusJob(Vector3 point)
    {
        Spectator?.StopFollowing();
        CameraNavigation.FocusGround(Units.Camera, point);
    }

    // 화면 밖 아군 건물·영웅의 HP가 줄면 가장자리 알림을 띄웁니다. 첫 HP는 기준값으로만 저장합니다.
    private void NotifyAttackAlert(HealthSnapshot health)
    {
        bool known = _lastHealth.TryGetValue(health.Id, out float previous);
        _lastHealth[health.Id] = health.Current;
        if (!known || health.Current >= previous || LocalRole is PlayerRole.None or PlayerRole.Spectator) return;
        uint team = Units?.LocalTeam ?? 0;
        if (team == 0 || Alerts == null) return;
        if (Buildings != null && Buildings.TryGetBuilding(health.Id, out Building building) &&
            building.SideId == team && !building.IsUnderConstruction)
            Alerts.Notify(health.Id, building.GlobalPosition, building: true);
        else if (Units.TryGetUnit(health.Id, out Unit unit) && unit.Team == team &&
                 UnitCatalog.IsHero(unit.UnitType) && !unit.IsDying)
            Alerts.Notify(health.Id, unit.GlobalPosition, building: false);
    }

    private void MoveCameraFromMinimap(Vector3 point)
    {
        Spectator?.StopFollowing();
        _playerInput.CancelTargeting();
        CameraNavigation.FocusGround(Units.Camera, point);
    }

    private void FocusHome()
    {
        if (!Map.IsSynchronized || Result != null) return;
        if (TryGetHomePosition(out Vector3 home)) CameraNavigation.FocusGround(Units.Camera, home);
    }

    private bool TryGetHomePosition(out Vector3 home)
    {
        home = default;
        if (LocalRole == PlayerRole.Spectator && Map.HasMap)
        {
            Vector2 center = Map.GridOrigin + new Vector2(Map.GridSize.X, Map.GridSize.Y) * Map.CellSize * .5f;
            home = new Vector3(center.X, 0, center.Y);
            return true;
        }
        if (LocalRole == PlayerRole.Hero)
        {
            foreach (Unit unit in Units.LiveUnits)
                if (unit.UnitType == LocalHeroType && Units.CanControl(unit))
                {
                    home = unit.GlobalPosition;
                    return true;
                }
        }
        else if (LocalRole == PlayerRole.Commander) return Map.TryGetBasePosition(Units.LocalTeam, out home);
        return false;
    }

    public override void _Process(double delta)
    {
        if (_autoFrameStart && !_startingViewPlaced) FrameStartingView();
        Shop?.SetHeroAvailability(Map.IsSynchronized && Result==null && LocalRole==PlayerRole.Hero &&
            Skills?.CanRecall==true && Shop.Inventory?.CanShop==false);
    }

    private void RequestRecall()
    {
        if (LocalRole!=PlayerRole.Hero || !Map.IsSynchronized || Result!=null ||
            Skills?.CanRecall!=true || Shop?.Inventory?.CanShop!=false || Skills.HeroUnitId is not uint id) return;
        _playerInput?.ResetInteraction();
        SendCommand(Protocol.BuildRecall(id));
    }

    // 죽어 있을 때도 해산할 수 있습니다. 서버가 호위대를 제자리 경계로 돌리고, 이 영웅을 가리키던 병력 랠리도 지웁니다.
    private void RequestEscortRelease()
    {
        if (LocalRole!=PlayerRole.Hero || !Map.IsSynchronized || Result!=null || Shop?.EscortCount is not >0) return;
        SendCommand(Protocol.EscortRelease);
    }

    // How far the camera zooms out (orthographic size): the same for every role, spectators included
    // (2026-12-14). Kept close so the heavier unit models read well; the minimap shows the whole map.
    // The closest zoom is ArenaCamera.gd's minimum_size, also shared. The match starts at CameraStartSize.
    public const float CameraMaxSize = 30, CameraStartSize = 30;

    private void FrameStartingView()
    {
        if (!Map.IsSynchronized || Result != null || !TryGetHomePosition(out Vector3 home)) return;
        Units.Camera.Size = CameraStartSize;
        CameraNavigation.FocusGround(Units.Camera, home);
        _startingViewPlaced = true;
    }

    private void SelectUnit(Unit unit)
    {
        if (LocalRole == PlayerRole.Hero) { UnitInfo?.Inspect(unit); return; }
        Buildings?.ClearSelection();
        Units.SelectSingle(unit);
        OnSelectionMade();
    }

    private void UpgradeHeroSkill(int slot)
    {
        if (Map.IsSynchronized && LocalRole == PlayerRole.Hero && Skills?.CanUpgrade(slot) == true)
            SendCommand(Protocol.BuildUpgradeSkill(slot));
    }

    private void CastHeroSkill(SkillInput input)
    {
        if (Map.IsSynchronized && LocalRole == PlayerRole.Hero && Skills?.CanUse(input.Slot) == true &&
            Skills.HeroUnitId is uint id && Skills.Definition(input.Slot) is SkillDefinitionSnapshot definition)
            Units.RequestHeroSkill(definition, id, input);
    }

    private void ShowSkillRange(int? slot)
    {
        _skillRange.Clear();
        if (!slot.HasValue || !Map.IsSynchronized || LocalRole != PlayerRole.Hero ||
            Skills?.CanUse(slot.Value) != true || Skills.HeroUnitId is not uint id ||
            Skills.Definition(slot.Value) is not SkillDefinitionSnapshot definition ||
            !Units.TryGetUnit(id, out Unit hero) || !Units.CanControl(hero)) return;
        _skillRange.Show(hero, definition.Range, Fog?.UnitBodyRadius(hero) ?? hero.PlacementRadius);
    }

    private void SelectBuilding(Building building)
    {
        if (LocalRole == PlayerRole.Hero) { UnitInfo?.Clear(); return; }
        Units.ClearSelection();
        Buildings?.SelectSingle(building);
        OnSelectionMade();
    }

    // A tree is only inspected: it takes no commands and joins no group.
    private void SelectResource(ResourceNode tree)
    {
        if (LocalRole == PlayerRole.Hero) { UnitInfo?.Clear(); return; }
        Units.ClearSelection();
        Buildings?.ClearSelection();
        Resources?.SelectSingle(tree);
    }

    // Any unit or building selection, however it was made, replaces an inspected tree.
    private void DropResourceSelection()
    {
        if (Units.SelectedUnitIds.Count > 0 || Units.InspectedUnit != null || Buildings?.SelectedBuilding != null)
            Resources?.ClearSelection();
    }

    private void OnAttackTargetingChanged(bool active) => RefreshAttackRanges();

    private void ClearAttackRanges()
    {
        foreach (RangeIndicator ring in _attackRanges) ring.Clear();
        _attackRanges.Clear();
    }

    private void RefreshAttackRanges()
    {
        ClearAttackRanges();
        if (_playerInput?.IsAttackTargeting != true || !Map.IsSynchronized || Result != null ||
            LocalRole is not (PlayerRole.Hero or PlayerRole.Commander)) return;
        foreach (uint id in Units.SelectedUnitIds)
        {
            if (!Units.TryGetUnit(id, out Unit unit) || !Units.CanControl(unit) ||
                !unit.IsVisibleInTree() || unit.Stats is not { Interval: > 0 } stats) continue;
            var ring = new RangeIndicator("AttackRangeRing", new Color(1f, .76f, .25f, .95f));
            ring.Show(unit, stats.Range, Fog?.UnitBodyRadius(unit) ?? unit.PlacementRadius);
            _attackRanges.Add(ring);
        }
    }

    private void ClearSelection()
    {
        UnitInfo?.Clear();
        Units.ClearSelection();
        Buildings?.ClearSelection();
        Resources?.ClearSelection();
    }

    private void SelectBox(Rect2 rect)
    {
        if (LocalRole == PlayerRole.Hero) { UnitInfo?.Clear(); return; }
        Buildings?.ClearSelection();
        Resources?.ClearSelection();
        Units.SelectBox(rect);
        OnSelectionMade();
    }

    private void OnMessage(string message)
    {
        string[] parts = message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return;
        if (Result != null) return;

        switch (parts[0])
        {
            case "MAP":
                _startingViewPlaced = false;
                ResetTribute();
                SetPlayerRole(PlayerRole.None);
                _playerInput?.ResetInteraction();
                Stock?.Clear();
                Fog?.Reset();
                Minimap?.Reset();
                if (!Map.AcceptMap(parts)) { RejectMap(); return; }
                Units.Clear();
                Buildings?.Clear();
                if (RequestedRole is not (PlayerRole.Commander or PlayerRole.Hero) &&
                    !(RequestedRole == PlayerRole.Spectator && _matchSession?.Match?.Role == "SPECTATOR"))
                {
                    ShowStatus(Lang.T("접속 역할을 선택해 주세요."));
                    return;
                }
                _net.Send(_matchSession?.Match is { } match
                    ? $"MAP_READY {Map.MapHash} TICKET {match.Ticket}"
                    : Protocol.BuildMapReady(Map.MapHash, RequestedRole, RequestedHeroType));
                return;
            case "TREE":
                if (!Map.ApplyTree(parts)) RejectMap();
                else Fog?.Invalidate();
                Minimap?.Invalidate();
                return;
            case "LOG_ZONE_ROW":
                if (!Map.ApplyZoneRow(parts, ZoneKind.Gather)) RejectMap();
                return;
            case "STORE_ZONE_ROW":
                if (!Map.ApplyZoneRow(parts, ZoneKind.Store)) RejectMap();
                return;
            case "PILE":
                if (!Map.ApplyPile(parts)) RejectMap();
                return;
            case "PILE_HIT":
                HandlePileHit(parts);
                return;
            case "STORE_FULL":
                Placement?.Notice(parts.Length > 1 && parts[1] == "2"
                    ? Lang.T("저장 공간 부족 · HQ 옆 기름 적재")
                    : Lang.T("저장 공간 부족 · HQ 옆 목재 적재"), true);
                return;
            case "JOB":
                if (Buildings != null && !Buildings.HandleJob(parts)) GD.PushWarning("잘못된 JOB 메시지: " + message);
                return;
            case "WORLD_READY":
                if (parts.Length != 1 || !Map.CompleteSync()) { RejectMap(); return; }
                if (SyncStatus != null) SyncStatus.Hide();
                Minimap?.Invalidate();
                return;
        }
        if (!Map.IsSynchronized)
            return;

        switch (parts[0])
        {
            case "MATCH_END":
                if (MatchResultSnapshot.TryParse(parts, out var result))
                {
                    Result = result;
                    ResetTribute();
                    _playerInput?.ResetInteraction();
                    Placement?.Cancel();
                    Minions?.SetRole(false);
                    _skillRange.Clear();
                    _firstGuide?.Finish();
                    ProcessMode = ProcessModeEnum.Disabled;
                    _matchSession?.Finish(result, Units.LocalTeam);
                }
                break;
            case "TICK":
                Units.HandleTick(parts);
                Skills?.HandleTick(parts);
                Teammates?.HandleTick(parts);
                _battleGuide?.HandleTick(parts);
                if (parts.Length == 2 && uint.TryParse(parts[1], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out uint tick))
                {
                    _serverTick = tick;
                    Shop?.SetTick(tick);
                    foreach (Unit unit in Units.LiveUnits) unit.EffectTick=tick;
                    Minions?.SetTick(tick);
                    _tributeView?.SetTick(tick);
                    _tributePanel?.SetTick(tick);
                    foreach (var nugget in _nuggets.Values) nugget.SetTick(tick);
                    foreach (var ether in _ether.Values) ether.SetTick(tick);
                    Minimap?.SetEtherTick(tick);
                }
                break;
            case "NUGGET":
                if (GoldNuggetSnapshot.TryParse(parts, out var gold))
                {
                    if (!_nuggets.TryGetValue(gold.Id, out var view))
                    { view = new GoldNuggetView { Name = $"GoldNugget_{gold.Id}" }; _nuggets.Add(gold.Id, view); AddChild(view); }
                    view.Apply(gold, _serverTick, Units.LocalTeam);
                }
                break;
            case "NUGGET_REMOVE":
                if (parts.Length == 2 && WireNumber.UInt(parts[1], out uint nuggetId) && _nuggets.Remove(nuggetId, out var collected))
                { collected.Deactivate(); collected.QueueFree(); }
                break;
            case "ETHER":
                if (EtherSnapshot.TryParse(parts, out var etherSource))
                {
                    if (!_ether.TryGetValue(etherSource.Id, out var etherView))
                    {
                        etherView = new EtherSourceView { Name = $"Ether_{etherSource.Id}" };
                        etherView.Apply(etherSource, _serverTick); // 모양(분출구·가스통)은 _Ready 전에 정해진다
                        _ether.Add(etherSource.Id, etherView); AddChild(etherView);
                    }
                    etherView.Apply(etherSource, _serverTick);
                    Minimap?.SetEther(_ether.Values);
                }
                break;
            case "ETHER_REMOVE":
                if (parts.Length == 2 && WireNumber.UInt(parts[1], out uint etherId) && _ether.Remove(etherId, out var picked))
                { picked.Deactivate(); picked.QueueFree(); Minimap?.SetEther(_ether.Values); }
                break;
            case "TRIBUTE":
                if (TributeSnapshot.TryParse(parts, out var tribute))
                {
                    foreach (string alert in TributeSounds.Between(Tribute, tribute)) Sfx.Alert(alert);
                    Tribute = tribute;
                    ApplyTribute();
                }
                break;
            case "ITEM_CATALOG":
                if (HeroItemDefinition.TryParseCatalog(message,out var catalog)) Shop?.ApplyCatalog(catalog);
                break;
            case "TEAM_TIER":
                Buildings?.HandleTeamTier(parts);
                if (LocalRole == PlayerRole.Commander && Buildings != null) Minions?.SetTeamTier(Buildings.TeamTier(Units.LocalTeam).Tier);
                break;
            case "ARMY_UPGRADE":
                Buildings?.HandleArmyUpgrade(parts);
                break;
            case "MINION_UPGRADE_STEP":
                Buildings?.HandleMinionUpgradeStep(parts);
                break;
            case "KNIGHT_RESEARCH":
                Buildings?.HandleKnightResearch(parts);
                break;
            case "KNIGHT_PLATE":
                Buildings?.HandleKnightPlate(parts);
                break;
            case "ITEM_RESEARCH":
                Buildings?.HandleItemResearch(parts);
                break;
            case "FLAME_RESEARCH":
                Buildings?.HandleFlameResearch(parts);
                break;
            case "HERO_ITEMS":
                if (LocalRole==PlayerRole.Hero && HeroInventorySnapshot.TryParse(parts,out var inventory)) Shop?.ApplyInventory(inventory);
                break;
            case "ITEM_CRATE":
                if ((Units.LocalTeam!=0 || LocalRole==PlayerRole.Spectator) && ItemCrateSnapshot.TryParse(parts,out var crate))
                {
                    if (!_crates.TryGetValue(crate.Id,out var view))
                    { view=new ItemCrateView { Name=$"ItemCrate_{crate.Id}" };_crates.Add(crate.Id,view);AddChild(view); }
                    view.Apply(crate,Units.LocalTeam,Shop?.Catalog.GetValueOrDefault(crate.ItemId)?.DisplayName ?? Lang.T("보급 상자"));
                }
                break;
            case "ITEM_CRATE_REMOVE":
                if (parts.Length==2 && WireNumber.UInt(parts[1],out uint crateId) && _crates.Remove(crateId,out var removedCrate))
                {
                    // The message has no reason; the owner's hero beside the crate means it was handed over.
                    if (removedCrate.Visible && ItemCrateHandoff.Receiver(removedCrate,Units.LiveUnits) is { } receiver)
                        ItemCrateHandoff.Spawn(this,removedCrate,receiver);
                    removedCrate.Deactivate();removedCrate.QueueFree();
                }
                break;
            case "RECALL":
                if (LocalRole==PlayerRole.Hero && RecallSnapshot.TryParse(parts,out var recall) && Skills?.HeroUnitId==recall.HeroId)
                    Shop?.SetRecall(recall);
                break;
            case "ESCORT": // ESCORT 영웅플레이어ID 호위수: 내 영웅의 호위대 크기만 상점 줄에 보입니다.
                if (parts.Length == 3 && WireNumber.UInt(parts[1], out uint escortHero) && int.TryParse(parts[2], out int escorts) && escorts >= 0)
                {
                    if (LocalRole == PlayerRole.Hero && escortHero == Units.LocalPlayerId) Shop?.SetEscort(escorts);
                }
                else GD.PushWarning("잘못된 ESCORT 메시지: " + message);
                break;
            case "RESPAWN":
                if (LocalRole == PlayerRole.Hero) Skills?.HandleRespawn(parts);
                break;
            case "AWAY":
                if (parts.Length == 3 && WireNumber.UInt(parts[1], out uint awayPlayer) && parts[2] is "0" or "1")
                {
                    bool away = parts[2] == "1";
                    if (away) _away.Add(awayPlayer); else _away.Remove(awayPlayer);
                    Teammates?.SetAway(awayPlayer, away);
                    RefreshAwayNotice();
                }
                break;
            case "SIGNAL":
                if (SignalSnapshot.TryParse(parts, out var signal)) Signals?.Add(signal, PlayerName(signal.Sender));
                break;
            case "TEAM_RESPAWN":
                if (TeamRespawnSnapshot.TryParse(parts, out var teamRespawn)) Teammates?.HandleRespawn(teamRespawn);
                break;
            case "TICK_END":
                Units.HandleTickEnd(parts);
                break;
            case "WELCOME":
                if (WelcomeSnapshot.TryParse(parts, out var welcome))
                {
                    Units.SetLocalPlayer(welcome.PlayerId, welcome.Team);
                    Buildings?.SetLocalTeam(welcome.Team);
                    Fog?.SetTeam(welcome.Team);
                    Minimap?.SetTeam(welcome.Team);
                    SetPlayerRole(welcome.Role, welcome.HeroType, welcome.PlayerId, welcome.Team);
                    ApplyTribute();
                }
                break;
            case "SIGHT":
                Fog?.HandleSight(parts);
                break;
            case "REQUIRES":
                Buildings?.HandleRequirements(parts);
                break;
            case "REQUIRES_TIER":
                Buildings?.HandleTierRequirements(parts);
                break;
            case "TRAIN_DEF":
                Buildings?.HandleTrainingDefinition(parts);
                break;
            case "TRAIN_TIME":
                Buildings?.HandleTrainingTime(parts);
                break;
            case "BUILD_DEF":
                Buildings?.HandleBuildingDefinition(parts);
                break;
            case "BODY":
                Fog?.HandleBody(parts);
                RefreshAttackRanges();
                break;
            case "BUILDING_VISION":
                Fog?.HandleBuildingVision(parts);
                Minimap?.Invalidate();
                break;
            case "BUILDING_HIDE":
                if (parts.Length == 2 && uint.TryParse(parts[1], out uint hiddenBuilding)) Fog?.ForgetBuilding(hiddenBuilding);
                Buildings?.HandleHide(parts);
                Fog?.Invalidate();
                Minimap?.Invalidate();
                break;
            case "UNIT":
                Units.HandleSpawn(parts);
                Skills?.HandleUnit(parts);
                Teammates?.HandleUnit(parts);
                Fog?.Invalidate();
                Minimap?.Invalidate();
                break;
            case "BUILDING":
                Buildings?.HandleSpawn(parts);
                Fog?.Invalidate();
                Minimap?.Invalidate();
                break;
            case "CONSTRUCTION":
                Buildings?.HandleConstruction(parts);
                Fog?.Invalidate();
                break;
            case "QUEUE":
                Buildings?.HandleProduction(parts);
                break;
            case "RALLY":
                Buildings?.HandleRally(parts);
                break;
            case "WORKER_TARGET":
                if (ArmyCount != null && !ArmyCount.HandleWorkerTarget(parts)) GD.PushWarning("잘못된 WORKER_TARGET 메시지: " + message);
                break;
            case "ARMY_RALLY":
                if (Buildings != null && !Buildings.HandleArmyRally(parts)) GD.PushWarning("잘못된 ARMY_RALLY 메시지: " + message);
                break;
            case "TUNNEL_LINK":
                Buildings?.HandleTunnelLink(parts);
                break;
            case "PUMP_STAFF":
                if (Buildings != null && !Buildings.HandlePumpStaff(parts)) GD.PushWarning("잘못된 PUMP_STAFF 메시지: " + message);
                break;
            case "POS":
                Units.HandlePosition(parts);
                Fog?.Invalidate();
                Minimap?.Invalidate();
                break;
            case "HP":
                if (HealthSnapshot.TryParse(parts, out var health))
                {
                    NotifyAttackAlert(health);
                    Units.HandleHealth(health);
                    Buildings?.HandleHealth(health);
                    Skills?.HandleHealth(health);
                    Teammates?.HandleHealth(health);
                }
                break;
            case "SHIELD":
                if (ShieldSnapshot.TryParse(parts, out var shield))
                {
                    Units.HandleShield(shield);
                    Buildings?.HandleShield(shield);
                    Skills?.HandleShield(shield);
                }
                break;
            case "MANA":
                if (ManaSnapshot.TryParse(parts, out var mana) && Units.TryGetUnit(mana.Id, out Unit manaUnit) &&
                    UnitCatalog.HasMana(manaUnit.UnitType) && Units.CanInspect(manaUnit))
                {
                    manaUnit.Mana = mana;
                    if (UnitCatalog.IsHero(manaUnit.UnitType))
                    {
                        Skills?.ApplyMana(mana.Id, mana.Current, mana.Maximum);
                        Teammates?.HandleMana(mana);
                    }
                }
                break;
            case "MANA_COST":
                if (ManaCostSnapshot.TryParse(parts, out var manaCost)) Skills?.HandleManaCost(manaCost);
                break;
            case "STATS":
                if (StatsSnapshot.TryParse(parts, out var stats))
                {
                    if (Units.TryGetUnit(stats.Id, out Unit statsUnit))
                    {
                        statsUnit.Stats = stats;
                        if (Units.SelectedUnitIds.Contains(stats.Id))
                            RefreshAttackRanges();
                    }
                    if (Buildings != null && Buildings.TryGetBuilding(stats.Id, out Building statsBuilding)) statsBuilding.Stats = stats;
                    Fog?.Invalidate();
                }
                break;
            case "HERO_SKILLS":
                if (LocalRole == PlayerRole.Hero && HeroSkillProgressSnapshot.TryParse(parts, out var progress)) Skills?.HandleProgress(progress);
                break;
            case "HERO_ABILITY":
                if (LocalRole == PlayerRole.Hero)
                {
                    var abilityParts = (string[])parts.Clone(); abilityParts[0] = "ABILITY";
                    if (SkillDefinitionSnapshot.TryParse(abilityParts, out var ownAbility)) Skills?.HandleHeroDefinition(ownAbility);
                }
                break;
            case "EXP":
                if (LocalRole == PlayerRole.Hero && HeroExperienceSnapshot.TryParse(parts, out var experience))
                    UnitInfo?.ApplyExperience(experience);
                break;
            case "TEAM_LEVEL":
                if (TeamLevelSnapshot.TryParse(parts, out var teamLevel)) _battleGuide?.ApplyTeamLevel(teamLevel);
                break;
            case "TEAM_EXP":
                if (TeamExperienceSnapshot.TryParse(parts, out var teamExperience) &&
                    (LocalRole == PlayerRole.Spectator ||
                     LocalRole is PlayerRole.Hero or PlayerRole.Commander && teamExperience.Team == Units.LocalTeam))
                    _battleGuide?.ApplyTeamExperience(teamExperience);
                break;
            case "COOLDOWN":
                if (LocalRole == PlayerRole.Hero && SkillCooldownSnapshot.TryParse(parts, out var cooldown))
                    Skills?.ApplyCooldown(cooldown);
                break;
            case "SKILL_ACTIVE":
                if (LocalRole == PlayerRole.Hero && SkillActiveSnapshot.TryParse(parts, out var activeSkill))
                    Skills?.ApplyActive(activeSkill);
                break;
            case "ABILITY":
                if (SkillDefinitionSnapshot.TryParse(parts, out var definition)) Skills?.HandleDefinition(definition);
                break;
            case "CONTROL":
                if (ControlSnapshot.TryParse(parts, out var control)) Skills?.HandleControl(control);
                break;
            case "SKILL":
                if (SkillActivationSnapshot.TryParse(parts, out var skill) && Units.TryGetUnit(skill.CasterId, out Unit caster) &&
                    Units.CanInspect(caster))
                {
                    Node3D shotTarget = null;
                    if (caster.UnitType == UnitCatalog.HeroMarshal && skill.Slot == 0 && skill.TargetId is uint targetId)
                    {
                        if (Units.TryGetUnit(targetId, out Unit targetUnit) && Units.CanInspect(targetUnit))
                            shotTarget = targetUnit;
                        else if (Buildings != null && Buildings.TryGetBuilding(targetId, out Building targetBuilding) &&
                            Buildings.CanInspect(targetBuilding))
                            shotTarget = targetBuilding;
                    }
                    foreach (Node child in caster.GetChildren())
                    {
                        // Every accepted shot replaces its target, including an unavailable target.
                        if (child is MarshalAnimation marshalAnimation && skill.Slot == 0)
                            marshalAnimation.AimShot(shotTarget);
                        if (child is ISkillPresentation presentation) presentation.PlaySkill(skill.Slot, skill.Empowered);
                    }
                }
                break;
            case "WOLF":
                if (WolfEffectSnapshot.TryParse(parts, out var wolf) &&
                    Units.TryGetUnit(wolf.UnitId, out Unit wolfUnit) && wolfUnit.UnitType == UnitCatalog.HeroTest &&
                    Units.CanInspect(wolfUnit))
                {
                    wolfUnit.WolfEffects = wolf;
                    Skills?.HandleWolfEffects(wolf);
                }
                break;
            case "GOLEM":
                if (GolemEffectSnapshot.TryParse(parts, out var golem) &&
                    Units.TryGetUnit(golem.UnitId, out Unit golemUnit) && golemUnit.UnitType == UnitCatalog.HeroGolem &&
                    Units.CanInspect(golemUnit))
                {
                    golemUnit.GolemEffects = golem;
                    Skills?.HandleGolemEffects(golem);
                }
                break;
            case "MARSHAL":
                if (MarshalEffectSnapshot.TryParse(parts,out var marshal) &&
                    Units.TryGetUnit(marshal.UnitId,out Unit marshalUnit) && marshalUnit.UnitType==UnitCatalog.HeroMarshal && Units.CanInspect(marshalUnit))
                { marshalUnit.MarshalEffects=marshal;marshalUnit.EffectTick=_serverTick;Skills?.HandleMarshalEffects(marshal); }
                break;
            case "MINION_RULES":
            case "MINION_XP_RULE":
            case "MINION_ADD_COST":
            case "MINION_OPTION":
            case "MINION_UPGRADE":
            case "MINION_LANE":
            case "MINION_WAVE":
                if (LocalRole == PlayerRole.Commander) Minions?.HandleMessage(parts);
                break;
            case "MINION_HEAL":
                Units.HandleMinionHeal(parts);
                break;
            case "MINION_ARC":
                Units.HandleMinionArc(parts);
                break;
            case "DEATH":
                if (DeathSnapshot.TryParse(parts, out var death)) Units.HandleDeath(death);
                break;
            case "RAM_IMPACT":
                if (RamImpactSnapshot.TryParse(parts, out var impact)) Units.HandleRamImpact(impact);
                break;
            case "STATE":
                if (StateSnapshot.TryParse(parts, out var state))
                {
                    Units.HandleState(state);
                    Buildings?.HandleState(state);
                    Skills?.HandleState(state);
                }
                break;
            case "SIEGE_STATE":
                if (SiegeSnapshot.TryParse(parts, out var siege)) Units.HandleSiege(siege);
                break;
            case "KNIGHT_CHARGE":
                if (KnightChargeSnapshot.TryParse(parts, out var charge)) Units.HandleKnightCharge(charge, _serverTick);
                break;
            case "HEALING":
                if (HealingSnapshot.TryParse(parts, out var healing)) Units.HandleHealing(healing);
                break;
            case "STOCK":
                Stock?.HandleStock(parts);
                if (LocalRole == PlayerRole.Commander) Buildings?.HandleCommanderStock(parts);
                if (LocalRole == PlayerRole.Commander) Minions?.HandleStock(parts);
                break;
            case "REMOVE":
                if (parts.Length==2 && WireNumber.UInt(parts[1],out uint removedHero) && Skills?.HeroUnitId==removedHero) Shop?.SetRecall(default);
                if (parts.Length == 2 && uint.TryParse(parts[1], out uint removedBuilding)) Fog?.ForgetBuilding(removedBuilding);
                Units.HandleRemove(parts);
                Buildings?.HandleRemove(parts);
                Skills?.HandleRemove(parts);
                Teammates?.HandleRemove(parts);
                Fog?.Invalidate();
                Minimap?.Invalidate();
                break;
            case "HIDE":
                if (parts.Length==2 && WireNumber.UInt(parts[1],out uint hiddenHero) && Skills?.HeroUnitId==hiddenHero) Shop?.SetRecall(default);
                Units.HandleHide(parts);
                Skills?.HandleRemove(parts);
                Fog?.Invalidate();
                Minimap?.Invalidate();
                break;
            case "ERR":
                Shop?.Notice(message.Length>4 ? message[4..] : Lang.T("요청을 처리할 수 없습니다."));
                Minions?.HandleMessage(parts);
                Placement?.Notice(message.Length > 4 ? message[4..] : Lang.T("요청을 처리할 수 없습니다."), true);
                GD.Print($"서버 안내: {message}");
                break;
            default:
                GD.Print($"받음: {message}");
                break;
        }
    }

    private void SendCommand(string command)
    {
        if (!Map.IsSynchronized || Result != null || LocalRole == PlayerRole.Spectator) return;
        _net.Send(command);
        OrderSound.For(command);
        GD.Print($"전송 요청: {command}");
    }

    private void SetPlayerRole(PlayerRole role, uint? heroType = null, uint playerId = 0, uint team = 0)
    {
        LocalRole = role;
        if (Units?.Camera is Camera3D camera && camera.HasMethod("limit_zoom")) // ArenaCamera.gd
        {
            camera.Call("limit_zoom", CameraMaxSize);
            camera.Set("edge_speed_scale", Settings.EdgeScrollSpeedNow);
        }
        _away.Clear(); // The snapshot after WELCOME lists the seats the AI plays now.
        RefreshAwayNotice();
        Buildings?.ResetTeamTiers();
        if (Units != null) Units.CommanderControl = role == PlayerRole.Commander;
        LocalHeroType = role == PlayerRole.Hero ? heroType : null;
        if (role == PlayerRole.Hero)
        {
            Buildings?.ClearSelection();
            Resources?.ClearSelection();
            Placement?.Cancel();
        }
        Units?.SetHeroControl(LocalHeroType);
        Units?.SetSpectator(role == PlayerRole.Spectator);
        Fog?.SetSpectator(role == PlayerRole.Spectator);
        if (_playerInput != null) _playerInput.Spectating = role == PlayerRole.Spectator;
        if (Spectator != null) { Spectator.Visible = role == PlayerRole.Spectator; Spectator.StopFollowing(); }
        if (Details != null) Details.Visible = role is PlayerRole.Commander or PlayerRole.Spectator;
        if (Minions != null)
        {
            Minions.Clear();
            Minions.ConfigureLanes(Map?.LaneNames ?? Array.Empty<string>());
            Minions.SetRole(role == PlayerRole.Commander);
            Commands?.RestartProductionView();
            if (Buildings != null) Minions.SetTeamTier(Buildings.TeamTier(team).Tier);
        }
        if (Stock != null) Stock.Visible = role == PlayerRole.Commander;
        _battleGuide?.SetRole(role, team);
        _guideHeroStart = null;
        ArmyCount?.Clear();
        _firstGuide?.SetRole(role);
        // 숨겨진 명령 패널은 기존 A/S/D 입력 경로를 계속 제공한다.
        if (Commands != null) Commands.Visible = role == PlayerRole.Commander;
        UnitInfo?.SetHero(LocalHeroType, playerId, team);
        Skills?.SetHero(LocalHeroType, playerId, team);
        Teammates?.SetLocal(role, playerId, team);
        Shop?.SetRole(role==PlayerRole.Hero);
        Map?.SetLocalTeam(team);
        Signals?.Clear(); // Signals are moments; a new role or snapshot starts without them.
        Alerts?.Clear();
        _lastHealth.Clear();
        Signals?.SetCrateAllowed(role == PlayerRole.Hero);
    }

    // 첫 판 안내의 단계 i가 끝났는지, 이미 받은 상태로만 판단한다 (ui/FirstMatchGuide.cs).
    private bool FirstGuideStepDone(int step)
    {
        if (Units == null) return false;
        if (LocalRole == PlayerRole.Commander) return step switch
        {
            0 => Stock?.WoodGained == true,
            1 => Buildings != null && Buildings.LiveBuildings.Any(b => b.BuildingType == BuildingCatalog.Barracks && b.SideId == Units.LocalTeam),
            2 => Units.LiveUnits.Any(u => u.OwnerId == Units.LocalPlayerId &&
                u.UnitType is UnitCatalog.Knight or UnitCatalog.Archer or UnitCatalog.Medic),
            _ => false,
        };
        if (LocalRole != PlayerRole.Hero) return false;
        switch (step)
        {
            case 0:
                if (Skills?.HeroUnitId is not uint id || !Units.TryGetUnit(id, out Unit hero) || hero.IsDying) return false;
                _guideHeroStart ??= hero.ServerPosition;
                return hero.ServerPosition.DistanceTo(_guideHeroStart.Value) > 6;
            case 1:
                return Skills?.Progress is HeroSkillProgressSnapshot progress && progress.Rank(0) + progress.Rank(1) + progress.Rank(2) > 0;
            case 2:
                return _battleGuide?.Level(Units.LocalTeam) >= 3;
        }
        return false;
    }

    private void RefreshAwayNotice()
    {
        if (_awayNotice == null) return;
        _awayNotice.Visible = _away.Count > 0;
        _awayNotice.Text = Lang.F("연결 끊김 · AI가 대신 조종 중: {0}", string.Join(", ", _away.OrderBy(id => id).Select(PlayerName)));
    }

    private void ShowSignalWheel(Vector2? center, TeamSignalKind? choice) => Signals?.ShowWheel(center, choice);

    private void RequestMinimapSignal(Vector3 point) => RequestSignal(null, point, null);

    // Kind null: attack an enemy or neutral, "going" to an objective or our own unit or building,
    // otherwise danger. Only heroes ask for crates; the server checks the same rules.
    private void RequestSignal(Node3D target, Vector3 point, TeamSignalKind? kind)
    {
        if (LocalRole is not (PlayerRole.Commander or PlayerRole.Hero)) return;
        uint team = Units?.LocalTeam ?? 0;
        uint targetId = target switch
        {
            Unit unit => unit.UnitId,
            Building building => building.BuildingId,
            _ => 0,
        };
        kind ??= target switch
        {
            Unit unit when unit.Team != team => TeamSignalKind.Attack,
            Building building when building.SideId != team => TeamSignalKind.Attack,
            Unit or Building or TributeEventView or GoldNuggetView or ItemCrateView or EtherSourceView => TeamSignalKind.Going,
            _ => TeamSignalKind.Danger,
        };
        if (kind == TeamSignalKind.Crate && LocalRole != PlayerRole.Hero) return;
        SendCommand(Protocol.BuildSignal(kind.Value, point.X, point.Z, targetId));
    }

    private string PlayerName(uint player)
    {
        bool owns = false;
        foreach (Unit unit in Units.LiveUnits)
        {
            if (unit.OwnerId != player) continue;
            if (UnitCatalog.IsHero(unit.UnitType)) return UnitCatalog.Name(unit.UnitType);
            owns = true;
        }
        return Teammates?.NameOf(player) ?? (owns ? Lang.T("지휘관") : Lang.T("팀원"));
    }

    private void OnPositionsRendered()
    {
        foreach (var crate in _crates.Values)
            if (crate.Snapshot.CarrierId!=0 && Units.TryGetUnit(crate.Snapshot.CarrierId,out var carrier))
                crate.Position=carrier.GlobalPosition;
        Fog?.Invalidate();
        Minimap?.Invalidate();
    }

    private void ApplyTribute()
    {
        if (Tribute == null) return;
        _tributeView?.Apply(Tribute, _serverTick, Units.LocalTeam);
        _tributePanel?.Apply(Tribute, _serverTick, Units.LocalTeam);
        Minimap?.SetTribute(Tribute);
    }

    private void ResetTribute()
    {
        foreach (var crate in _crates.Values) { crate.Deactivate();crate.QueueFree(); }
        _crates.Clear();Shop?.SetRole(false);
        foreach (Node child in GetChildren()) if (child is ItemCrateHandoff) child.QueueFree();
        foreach (var nugget in _nuggets.Values) { nugget.Deactivate(); nugget.QueueFree(); }
        _nuggets.Clear();
        foreach (var ether in _ether.Values) { ether.Deactivate(); ether.QueueFree(); }
        _ether.Clear();
        Minimap?.SetEther(_ether.Values);
        Tribute = null;
        _serverTick = 0;
        _tributeView?.Reset();
        _tributePanel?.Reset();
        Minimap?.SetTribute(null);
    }

    // PILE_HIT 더미ID x z: 우리 자원 더미가 적에게 맞고 있습니다(서버가 같은 더미는 몇 초에 한 번만 보냄).
    // 미니맵과 신호 목록에 '위험' 신호로, 화면 위에 알림으로 보여 줍니다.
    private void HandlePileHit(string[] parts)
    {
        if (parts.Length != 4 ||
            !float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x) ||
            !float.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z)) return;
        Signals?.Add(new SignalSnapshot(0, TeamSignalKind.Danger, new Vector3(x, 0, z), 0), Lang.T("자원 더미"));
        Placement?.Notice(Lang.T("자원 더미가 공격받고 있습니다"), true);
    }

    private void RejectMap()
    {
        ResetTribute();
        SetPlayerRole(PlayerRole.None);
        Stock?.Clear();
        Fog?.Reset();
        Minimap?.Reset();
        Units.Clear();
        Buildings?.Clear();
        ShowStatus(Map.SyncError ?? Lang.T("맵 동기화 메시지가 올바르지 않습니다."));
        Map.StopSync();
        _net?.Disconnect();
    }

    private void OnConnectionClosed(string reason)
    {
        if (Result != null) return;
        ResetTribute();
        SetPlayerRole(PlayerRole.None);
        _playerInput?.ResetInteraction();
        Stock?.Clear();
        Fog?.Reset();
        Minimap?.Reset();
        Units.Clear();
        Buildings?.Clear();
        Map.StopSync();
        ShowStatus(Map.SyncError ?? reason);
    }

    private void ShowStatus(string message)
    {
        GD.Print($"연결 상태: {message}");
        if (SyncStatus != null) { SyncStatus.Text = message; SyncStatus.Show(); }
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(Shop)) { Shop.CommandRequested-=SendCommand;Shop.RecallRequested-=RequestRecall;Shop.EscortReleaseRequested-=RequestEscortRelease; }
        _skillRange.Clear();
        ClearAttackRanges();
        if (GodotObject.IsInstanceValid(Commands))
        {
            Commands.BuildRequested -= BeginPlacement;
            Commands.JobCancelRequested -= BeginJobCancel;
            Commands.GatherIdleRequested -= RequestGatherIdle;
            Commands.TunnelExitRequested -= BeginTunnelExit;
            Commands.ProductionViewChanged -= OnProductionViewChanged;
            Commands.ZoneRequested -= BeginZonePlacement;
        }
        if (GodotObject.IsInstanceValid(JobList)) JobList.FocusRequested -= FocusJob;
        if (GodotObject.IsInstanceValid(Minions))
        {
            Minions.CommandRequested -= SendMinionCommand;
            Minions.ViewChanged -= OnMinionViewChanged;
        }
        if (_playerInput != null && GodotObject.IsInstanceValid(Units))
        {
            _playerInput.UnitClicked -= SelectUnit;
            _playerInput.BuildingClicked -= SelectBuilding;
            _playerInput.ResourceClicked -= SelectResource;
            _playerInput.SelectionCleared -= ClearSelection;
            _playerInput.BoxSelectionRequested -= SelectBox;
            _playerInput.ContextClicked -= OnContextClicked;
            _playerInput.AttackTargetClicked -= Units.RequestAttack;
            _playerInput.AttackGroundClicked -= Units.RequestAttackMove;
            _playerInput.StopRequested -= Units.RequestStop;
            _playerInput.HoldRequested -= Units.RequestHold;
            _playerInput.SkillRequested -= CastHeroSkill;
            if (Skills != null) Skills.UpgradeRequested -= UpgradeHeroSkill;
            _playerInput.SkillTargetingChanged -= ShowSkillRange;
            _playerInput.AttackTargetingChanged -= OnAttackTargetingChanged;
            _playerInput.ModifiedUnitSelectionRequested -= ModifyUnitSelection;
            _playerInput.ModifiedBoxSelectionRequested -= ModifyBoxSelection;
            _playerInput.ControlGroupRequested -= HandleControlGroup;
            _playerInput.CameraHomeRequested -= FocusHome;
            _playerInput.SignalRequested -= RequestSignal;
            _playerInput.SignalWheelChanged -= ShowSignalWheel;
            if (GodotObject.IsInstanceValid(Minimap))
            {
                Minimap.CameraMoveRequested -= MoveCameraFromMinimap;
                Minimap.MoveRequested -= _playerInput.QueueMinimapMove;
                Minimap.AttackRequested -= _playerInput.QueueMinimapAttack;
                Minimap.AttackTargeting = null;
                Minimap.SignalRequested -= RequestMinimapSignal;
            }
        }

        if (GodotObject.IsInstanceValid(Units))
        {
            Units.SelectionChanged -= RefreshAttackRanges;
            Units.SelectionChanged -= DropResourceSelection;
            Units.CommandRequested -= SendCommand;
            Units.PositionsRendered -= OnPositionsRendered;
        }
        if (GodotObject.IsInstanceValid(Buildings)) Buildings.SelectionChanged -= DropResourceSelection;
        if (_net != null)
        {
            _net.MessageReceived -= OnMessage;
            _net.ConnectionClosed -= OnConnectionClosed;
            _net.Disconnect();
        }
    }
}
