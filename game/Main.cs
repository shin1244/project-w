using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// 입력·통신과 각 관리자를 연결합니다. 개별 오브젝트의 상태는 관리자에게 맡깁니다.
public partial class Main : Node3D, IServerRecords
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
    [Export] public PilotSkillPanel Skills;
    [Export] public UnitInfoPanel UnitInfo;
    [Export] public GearPanel Gears;
    // 접속 요청값. 실제 역할과 진영은 서버의 WELCOME으로 확정한다.
    [Export] public PlayerRole RequestedRole { get; set; } = PlayerRole.Commander;
    [Export] public uint RequestedPilotType { get; set; } = UnitCatalog.PilotWolf;
    public PlayerRole LocalRole { get; private set; }
    public uint? LocalPilotType { get; private set; }
    public MatchResultSnapshot Result { get; private set; }
    public TributeSnapshot Tribute { get; private set; }
    public PilotShopPanel Shop { get; private set; }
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
    private Vector3? _guidePilotStart;
    private TributeEventView _tributeView;
    private TributeEventPanel _tributePanel;
    // Team signals (pings) on the battlefield and minimap (docs/signals.md).
    public TeamSignals Signals { get; private set; }
    public AttackAlerts Alerts { get; private set; }
    public PumpStaffBadges PumpBadges { get; private set; }
    private readonly Dictionary<uint, HealthSnapshot> _lastHealth = new();
    // 본진·파일럿이 공격받는 소리를 언제 낼지 (audio/AttackNews.cs). 화살표는 맞을 때마다 뜹니다.
    private readonly AttackNews _baseAttacks = new(), _pilotAttacks = new();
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
        _net.Records = this;
        _net.ConnectionClosed += OnConnectionClosed;
        _matchSession = GetNodeOrNull<MatchSession>("/root/MatchSession");
        var match = _matchSession?.Match;
        if (match != null)
        {
            if (Spectator != null) Spectator.AIName = match.AI ?? "AI";
            RequestedRole = match.Role == "SPECTATOR" ? PlayerRole.Spectator : match.Role == "PILOT" ? PlayerRole.Pilot : PlayerRole.Commander;
            RequestedPilotType = match.Pilot;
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
            var trim = new HudTrim { Name = "HudTrim", Panels = new Control[] { Minimap, Details, Commands, Gears, Skills, UnitInfo } };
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
            Shop=new PilotShopPanel { Name="HeroShop" };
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
            Alerts.Panels = new Control[] { Stock, Minimap, Details, Commands, Commands?.PageTabs, Skills, UnitInfo, Gears, _battleGuide, _tributePanel,
                _firstGuide, Shop, Spectator, Teammates, JobList, ProductionQueue, ArmyCount, Groups }.Where(panel => panel != null).ToArray();
            // One look for every match panel (docs/hud-style.md); panels that set their own theme keep it.
            var hudTheme = GD.Load<Theme>("res://ui/HudTheme.tres");
            foreach (Node child in ui.GetChildren())
                if (child is Control control && control.Theme == null) control.Theme = hudTheme;
        }
        _playerInput = GetNode<PlayerInput>("PlayerInput");
        _playerInput.Gears = Gears;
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
        _playerInput.SkillRequested += CastPilotSkill;
        if (Skills != null) Skills.UpgradeRequested += UpgradePilotSkill;
        _playerInput.SkillTargetingChanged += ShowSkillRange;
        _playerInput.AttackTargetingChanged += OnAttackTargetingChanged;
        Units.SelectionChanged += RefreshAttackRanges;
        Units.SelectionChanged += DropResourceSelection;
        if (Buildings != null)
        {
            Buildings.SelectionChanged += DropResourceSelection;
            Buildings.ResearchFinished += OnResearchFinished;
        }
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
        if (Gears != null)
        {
            Gears.CommandRequested += SendGearCommand;
            Gears.ViewChanged += OnGearViewChanged;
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

    // 생산 패널 구역 쪽(Q 저장 · W 채집 · E 지우기)의 구역 도구를 집습니다. 쥔 도구와 같은 것을 다시 누르면 내려놓습니다.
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
        if (Units.RequestGatherIdle()) Placement?.Notice(Lang.T("쉬는 크루를 채집 구역으로 보냈습니다."), false);
    }

    private void BeginTunnelExit(Building tunnel)
    {
        _playerInput?.ResetInteraction();
        Placement?.BeginTunnelExit(tunnel);
    }

    private void SendGearCommand(ClientCommand command)
    {
        if (LocalRole == PlayerRole.Commander) SendCommand(command);
    }

    // 생산 패널에서는 우클릭이 랠리 지정입니다: 지형은 병력 공용 랠리, 나무나 Ctrl+우클릭은 크루 랠리.
    private void OnContextClicked(Node3D target, Vector3 point)
    {
        if (Commands is { ProductionView: true })
            Units.RequestProductionRally(target, point, Input.IsKeyPressed(Key.Ctrl));
        else
            Units.RequestContextOrder(target, point);
    }

    // 명령 패널이 지휘관의 생산 패널 쪽을 보는 동안 랠리 선·작업 목록을 보이고, 건설은 작업판(크루 ID 없이)으로 보냅니다.
    private void OnProductionViewChanged(bool on)
    {
        Buildings?.SetRallyOverview(on);
        if (Placement != null) Placement.BoardWork = on;
        if (JobList != null) JobList.Shown = on;
    }

    // 기어 배치(TAB)는 선택 정보 패널 자리에 열립니다. 명령 패널과는 따로 움직입니다.
    private void OnGearViewChanged(bool showGears)
    {
        if (Groups != null) Groups.AttachedPanel = showGears ? Gears : Details;
        if (Details != null) Details.Visible = LocalRole == PlayerRole.Spectator || LocalRole == PlayerRole.Commander && !showGears;
        _playerInput?.ResetInteraction();
        Placement?.Cancel();
        Commands?.CancelMenu();
    }

    // 유닛·건물을 고르는 입력: 명령 패널은 그 명령으로 돌아오고, 열려 있던 기어 배치는 닫혀 선택 정보가 보입니다.
    private void OnSelectionMade()
    {
        Commands?.ShowSelectionCommands();
        if (Units.SelectedUnitIds.Count > 0 || Buildings?.SelectedBuilding != null) Gears?.SetView(false);
    }

    private void ModifyUnitSelection(Unit unit, bool shift, bool sameType)
    {
        if (LocalRole == PlayerRole.Pilot) { UnitInfo?.Inspect(unit); return; }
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
        if (LocalRole == PlayerRole.Pilot) { UnitInfo?.Clear(); return; }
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

    private void OnResearchFinished(uint team)
    {
        if (LocalRole == PlayerRole.Commander && team == Units.LocalTeam) Sfx.Alert("research-done");
    }

    // 화면 밖 아군 건물·파일럿의 HP가 줄면 가장자리 알림을 띄웁니다. 첫 HP는 기준값으로만 저장합니다.
    // 최대 HP가 함께 준 것은 공격이 아니라 장비를 판 것입니다.
    private void NotifyAttackAlert(HealthSnapshot health)
    {
        bool known = _lastHealth.TryGetValue(health.Id, out HealthSnapshot previous);
        _lastHealth[health.Id] = health;
        if (!known || health.Current >= previous.Current || health.Maximum < previous.Maximum ||
            LocalRole is PlayerRole.None or PlayerRole.Spectator) return;
        uint team = Units?.LocalTeam ?? 0;
        if (team == 0 || Alerts == null) return;
        if (Buildings != null && Buildings.TryGetBuilding(health.Id, out Building building) &&
            building.SideId == team && !building.IsUnderConstruction)
        {
            bool away = Alerts.Notify(health.Id, building.GlobalPosition, building: true);
            // 지휘관은 모든 건물, 파일럿은 잃으면 지는 HQ와 요새만 듣습니다.
            if ((LocalRole == PlayerRole.Commander || building.BuildingType is BuildingCatalog.TownHall or BuildingCatalog.Fortress) &&
                _baseAttacks.Hit(building.GlobalPosition, !away, Sfx.Now)) Sfx.Alert("base-attack");
        }
        else if (Units.TryGetUnit(health.Id, out Unit unit) && unit.Team == team &&
                 UnitCatalog.IsPilot(unit.UnitType) && !unit.IsDying)
        {
            bool away = Alerts.Notify(health.Id, unit.GlobalPosition, building: false);
            if (LocalRole == PlayerRole.Pilot && Skills?.PilotUnitId == health.Id &&
                _pilotAttacks.Hit(unit.GlobalPosition, !away, Sfx.Now)) Sfx.Alert("pilot-attack");
        }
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
        if (LocalRole == PlayerRole.Pilot)
        {
            foreach (Unit unit in Units.LiveUnits)
                if (unit.UnitType == LocalPilotType && Units.CanControl(unit))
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
        Shop?.SetPilotAvailability(Map.IsSynchronized && Result==null && LocalRole==PlayerRole.Pilot &&
            Skills?.CanRecall==true && Shop.Inventory?.CanShop==false);
    }

    private void RequestRecall()
    {
        if (LocalRole!=PlayerRole.Pilot || !Map.IsSynchronized || Result!=null ||
            Skills?.CanRecall!=true || Shop?.Inventory?.CanShop!=false || Skills.PilotUnitId is not uint id) return;
        _playerInput?.ResetInteraction();
        SendCommand(Protocol.BuildRecall(id));
    }

    // 죽어 있을 때도 해산할 수 있습니다. 서버가 호위대를 제자리 경계로 돌리고, 이 파일럿을 가리키던 병력 랠리도 지웁니다.
    private void RequestEscortRelease()
    {
        if (LocalRole!=PlayerRole.Pilot || !Map.IsSynchronized || Result!=null || Shop?.EscortCount is not >0) return;
        SendCommand(Protocol.BuildEscortRelease());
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
        if (LocalRole == PlayerRole.Pilot) { UnitInfo?.Inspect(unit); return; }
        Buildings?.ClearSelection();
        Units.SelectSingle(unit);
        OnSelectionMade();
    }

    private void UpgradePilotSkill(int slot)
    {
        if (Map.IsSynchronized && LocalRole == PlayerRole.Pilot && Skills?.CanUpgrade(slot) == true)
            SendCommand(Protocol.BuildUpgradeSkill(slot));
    }

    private void CastPilotSkill(SkillInput input)
    {
        if (Map.IsSynchronized && LocalRole == PlayerRole.Pilot && Skills?.CanUse(input.Slot) == true &&
            Skills.PilotUnitId is uint id && Skills.Definition(input.Slot) is SkillDefinitionSnapshot definition)
            Units.RequestPilotSkill(definition, id, input);
    }

    private void ShowSkillRange(int? slot)
    {
        _skillRange.Clear();
        if (!slot.HasValue || !Map.IsSynchronized || LocalRole != PlayerRole.Pilot ||
            Skills?.CanUse(slot.Value) != true || Skills.PilotUnitId is not uint id ||
            Skills.Definition(slot.Value) is not SkillDefinitionSnapshot definition ||
            !Units.TryGetUnit(id, out Unit pilot) || !Units.CanControl(pilot)) return;
        _skillRange.Show(pilot, definition.Range, Fog?.UnitBodyRadius(pilot) ?? pilot.PlacementRadius);
    }

    private void SelectBuilding(Building building)
    {
        if (LocalRole == PlayerRole.Pilot) { UnitInfo?.Clear(); return; }
        Units.ClearSelection();
        Buildings?.SelectSingle(building);
        OnSelectionMade();
    }

    // A tree is only inspected: it takes no commands and joins no group.
    private void SelectResource(ResourceNode tree)
    {
        if (LocalRole == PlayerRole.Pilot) { UnitInfo?.Clear(); return; }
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
            LocalRole is not (PlayerRole.Pilot or PlayerRole.Commander)) return;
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
        if (LocalRole == PlayerRole.Pilot) { UnitInfo?.Clear(); return; }
        Buildings?.ClearSelection();
        Resources?.ClearSelection();
        Units.SelectBox(rect);
        OnSelectionMade();
    }

    private void OnMessage(ServerMessage kind, MessageReader fields)
    {
        if (Result != null) return;

        switch (kind)
        {
            case ServerMessage.Map:
                _startingViewPlaced = false;
                ResetTribute();
                SetPlayerRole(PlayerRole.None);
                _playerInput?.ResetInteraction();
                Stock?.Clear();
                Fog?.Reset();
                Minimap?.Reset();
                if (!Map.AcceptMap(fields)) { RejectMap(); return; }
                Units.Clear();
                Buildings?.Clear();
                if (RequestedRole is not (PlayerRole.Commander or PlayerRole.Pilot) &&
                    !(RequestedRole == PlayerRole.Spectator && _matchSession?.Match?.Role == "SPECTATOR"))
                {
                    ShowStatus(Lang.T("접속 역할을 선택해 주세요."));
                    return;
                }
                _net.Send(_matchSession?.Match is { } match
                    ? Protocol.BuildMapReady(Map.MapHash, match.Ticket)
                    : Protocol.BuildMapReady(Map.MapHash, RequestedRole, RequestedPilotType));
                return;
            case ServerMessage.Tree:
                if (!Map.ApplyTree(fields)) RejectMap();
                else Fog?.Invalidate();
                Minimap?.Invalidate();
                return;
            case ServerMessage.LogZoneRow:
                if (!Map.ApplyZoneRow(fields, ZoneKind.Gather)) RejectMap();
                return;
            case ServerMessage.StoreZoneRow:
                if (!Map.ApplyZoneRow(fields, ZoneKind.Store)) RejectMap();
                return;
            case ServerMessage.Pile:
                if (!Map.ApplyPile(fields)) RejectMap();
                return;
            case ServerMessage.PileHit:
                HandlePileHit(fields);
                return;
            case ServerMessage.StoreFull:
                Placement?.Notice(fields.UInt() == (uint)ResourceType.Oil
                    ? Lang.T("저장 공간 부족 · HQ 옆 기름 적재")
                    : Lang.T("저장 공간 부족 · HQ 옆 목재 적재"), true);
                return;
            case ServerMessage.Job:
                if (Buildings != null && !Buildings.HandleJob(fields)) GD.PushWarning("잘못된 JOB 메시지");
                return;
            case ServerMessage.WorldReady:
                if (!Map.CompleteSync()) { RejectMap(); return; }
                if (SyncStatus != null) SyncStatus.Hide();
                Minimap?.Invalidate();
                return;
        }
        if (!Map.IsSynchronized)
            return;

        switch (kind)
        {
            case ServerMessage.MatchEnd:
                if (MatchResultSnapshot.TryRead(fields, out var result))
                {
                    Result = result;
                    ResetTribute();
                    _playerInput?.ResetInteraction();
                    Placement?.Cancel();
                    Gears?.SetRole(false);
                    _skillRange.Clear();
                    _firstGuide?.Finish();
                    ProcessMode = ProcessModeEnum.Disabled;
                    _matchSession?.Finish(result, Units.LocalTeam);
                }
                break;
            case ServerMessage.Nugget:
                if (GoldNuggetSnapshot.TryRead(fields, out var gold))
                {
                    if (!_nuggets.TryGetValue(gold.Id, out var view))
                    { view = new GoldNuggetView { Name = $"GoldNugget_{gold.Id}" }; _nuggets.Add(gold.Id, view); AddChild(view); }
                    view.Apply(gold, _serverTick, Units.LocalTeam);
                }
                break;
            case ServerMessage.NuggetRemove:
                if (_nuggets.Remove(fields.UInt(), out var collected))
                { collected.Deactivate(); collected.QueueFree(); }
                break;
            case ServerMessage.Ether:
                if (EtherSnapshot.TryRead(fields, out var etherSource))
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
            case ServerMessage.EtherRemove:
                if (_ether.Remove(fields.UInt(), out var picked))
                { picked.Deactivate(); picked.QueueFree(); Minimap?.SetEther(_ether.Values); }
                break;
            case ServerMessage.Tribute:
                if (TributeSnapshot.TryRead(fields, out var tribute))
                {
                    foreach (string alert in TributeSounds.Between(Tribute, tribute)) Sfx.Alert(alert);
                    Tribute = tribute;
                    ApplyTribute();
                }
                break;
            case ServerMessage.ItemCatalog:
                if (PilotItemDefinition.TryReadCatalog(fields, out var catalog)) Shop?.ApplyCatalog(catalog);
                break;
            case ServerMessage.TeamTier:
                Buildings?.HandleTeamTier(fields);
                if (LocalRole == PlayerRole.Commander && Buildings != null) Gears?.SetTeamTier(Buildings.TeamTier(Units.LocalTeam).Tier);
                break;
            case ServerMessage.ArmyUpgrade:
                Buildings?.HandleArmyUpgrade(fields);
                break;
            case ServerMessage.GearUpgradeStep:
                Buildings?.HandleGearUpgradeStep(fields);
                break;
            case ServerMessage.RammerPlate:
                Buildings?.HandleRammerPlate(fields);
                break;
            case ServerMessage.ItemResearch:
                Buildings?.HandleItemResearch(fields);
                break;
            case ServerMessage.PilotItems:
                if (LocalRole==PlayerRole.Pilot && PilotInventorySnapshot.TryRead(fields, out var inventory)) Shop?.ApplyInventory(inventory);
                break;
            case ServerMessage.ItemCrate:
                if ((Units.LocalTeam!=0 || LocalRole==PlayerRole.Spectator) && ItemCrateSnapshot.TryRead(fields, out var crate))
                {
                    if (!_crates.TryGetValue(crate.Id,out var view))
                    { view=new ItemCrateView { Name=$"ItemCrate_{crate.Id}" };_crates.Add(crate.Id,view);AddChild(view); }
                    view.Apply(crate,Units.LocalTeam,Shop?.Catalog.GetValueOrDefault(crate.ItemId)?.DisplayName ?? Lang.T("보급 상자"));
                }
                break;
            case ServerMessage.ItemCrateRemove:
                if (_crates.Remove(fields.UInt(), out var removedCrate))
                {
                    // The message has no reason; the owner's pilot beside the crate means it was handed over.
                    if (removedCrate.Visible && ItemCrateHandoff.Receiver(removedCrate,Units.LiveUnits) is { } receiver)
                        ItemCrateHandoff.Spawn(this,removedCrate,receiver);
                    removedCrate.Deactivate();removedCrate.QueueFree();
                }
                break;
            case ServerMessage.Recall:
                if (LocalRole==PlayerRole.Pilot && RecallSnapshot.TryRead(fields, out var recall) && Skills?.PilotUnitId==recall.PilotId)
                    Shop?.SetRecall(recall);
                break;
            case ServerMessage.Escort: // ESCORT 파일럿플레이어ID 호위수: 내 파일럿의 호위대 크기만 상점 줄에 보입니다.
                uint escortPilot = fields.UInt();
                int escorts = fields.Count();
                if (fields.Done && LocalRole == PlayerRole.Pilot && escortPilot == Units.LocalPlayerId) Shop?.SetEscort(escorts);
                break;
            case ServerMessage.Respawn:
                if (LocalRole == PlayerRole.Pilot) Skills?.HandleRespawn(fields.UInt());
                break;
            case ServerMessage.Away:
                uint awayPlayer = fields.UInt();
                bool away = fields.Bool();
                if (!fields.Done) break;
                if (away) _away.Add(awayPlayer); else _away.Remove(awayPlayer);
                Teammates?.SetAway(awayPlayer, away);
                RefreshAwayNotice();
                break;
            case ServerMessage.Signal:
                if (SignalSnapshot.TryRead(fields, out var signal))
                {
                    Signals?.Add(signal, PlayerName(signal.Sender));
                    Sfx.Alert(SoundBank.Ping(signal.Kind));
                }
                break;
            case ServerMessage.TeamRespawn:
                if (TeamRespawnSnapshot.TryRead(fields, out var teamRespawn)) Teammates?.HandleRespawn(teamRespawn);
                break;
            case ServerMessage.Welcome:
                if (WelcomeSnapshot.TryRead(fields, out var welcome))
                {
                    Units.SetLocalPlayer(welcome.PlayerId, welcome.Team);
                    Buildings?.SetLocalTeam(welcome.Team);
                    Fog?.SetTeam(welcome.Team);
                    Minimap?.SetTeam(welcome.Team);
                    SetPlayerRole(welcome.Role, welcome.PilotType, welcome.PlayerId, welcome.Team);
                    ApplyTribute();
                }
                break;
            case ServerMessage.Sight:
                Fog?.HandleSight(fields);
                break;
            case ServerMessage.Requires:
                Buildings?.HandleRequirements(fields);
                break;
            case ServerMessage.RequiresTier:
                Buildings?.HandleTierRequirements(fields);
                break;
            case ServerMessage.TrainDef:
                Buildings?.HandleTrainingDefinition(fields);
                break;
            case ServerMessage.TrainTime:
                Buildings?.HandleTrainingTime(fields);
                break;
            case ServerMessage.BuildDef:
                Buildings?.HandleBuildingDefinition(fields);
                break;
            case ServerMessage.Body:
                Fog?.HandleBody(fields);
                RefreshAttackRanges();
                break;
            case ServerMessage.BuildingVision:
                Fog?.HandleBuildingVision(fields);
                Minimap?.Invalidate();
                break;
            case ServerMessage.BuildingHide:
                uint hiddenBuilding = fields.UInt();
                Fog?.ForgetBuilding(hiddenBuilding);
                Buildings?.HandleHide(hiddenBuilding);
                Fog?.Invalidate();
                Minimap?.Invalidate();
                break;
            case ServerMessage.Unit:
                if (!UnitSnapshot.TryRead(fields, out var unit)) break;
                Units.HandleSpawn(unit);
                Skills?.HandleUnit(unit);
                Teammates?.HandleUnit(unit);
                Fog?.Invalidate();
                Minimap?.Invalidate();
                break;
            case ServerMessage.Building:
                if (BuildingSnapshot.TryRead(fields, out var building)) Buildings?.HandleSpawn(building);
                Fog?.Invalidate();
                Minimap?.Invalidate();
                break;
            case ServerMessage.Construction:
                Buildings?.HandleConstruction(fields);
                Fog?.Invalidate();
                break;
            case ServerMessage.Rally:
                Buildings?.HandleRally(fields);
                break;
            case ServerMessage.CrewTarget:
                if (ArmyCount != null && !ArmyCount.HandleCrewTarget(fields)) GD.PushWarning("잘못된 CREW_TARGET 메시지");
                break;
            case ServerMessage.ArmyRally:
                if (Buildings != null && !Buildings.HandleArmyRally(fields)) GD.PushWarning("잘못된 ARMY_RALLY 메시지");
                break;
            case ServerMessage.TunnelLink:
                Buildings?.HandleTunnelLink(fields);
                break;
            case ServerMessage.PumpStaff:
                if (Buildings != null && !Buildings.HandlePumpStaff(fields)) GD.PushWarning("잘못된 PUMP_STAFF 메시지");
                break;
            case ServerMessage.ManaCost:
                if (ManaCostSnapshot.TryRead(fields, out var manaCost)) Skills?.HandleManaCost(manaCost);
                break;
            case ServerMessage.PilotSkills:
                if (LocalRole == PlayerRole.Pilot && PilotSkillProgressSnapshot.TryRead(fields, out var progress)) Skills?.HandleProgress(progress);
                break;
            case ServerMessage.PilotAbility:
                if (LocalRole == PlayerRole.Pilot && SkillDefinitionSnapshot.TryRead(fields, out var ownAbility)) Skills?.HandlePilotDefinition(ownAbility);
                break;
            case ServerMessage.Exp:
                if (LocalRole == PlayerRole.Pilot && PilotExperienceSnapshot.TryRead(fields, out var experience))
                    UnitInfo?.ApplyExperience(experience);
                break;
            case ServerMessage.TeamLevel:
                if (TeamLevelSnapshot.TryRead(fields, out var teamLevel)) _battleGuide?.ApplyTeamLevel(teamLevel);
                break;
            case ServerMessage.TeamExp:
                if (TeamExperienceSnapshot.TryRead(fields, out var teamExperience) &&
                    (LocalRole == PlayerRole.Spectator ||
                     LocalRole is PlayerRole.Pilot or PlayerRole.Commander && teamExperience.Team == Units.LocalTeam))
                    _battleGuide?.ApplyTeamExperience(teamExperience);
                break;
            case ServerMessage.Cooldown:
                if (LocalRole == PlayerRole.Pilot && SkillCooldownSnapshot.TryRead(fields, out var cooldown))
                    Skills?.ApplyCooldown(cooldown);
                break;
            case ServerMessage.SkillActive:
                if (LocalRole == PlayerRole.Pilot && SkillActiveSnapshot.TryRead(fields, out var activeSkill))
                    Skills?.ApplyActive(activeSkill);
                break;
            case ServerMessage.Ability:
                if (SkillDefinitionSnapshot.TryRead(fields, out var definition)) Skills?.HandleDefinition(definition);
                break;
            case ServerMessage.Skill:
                if (SkillActivationSnapshot.TryRead(fields, out var skill) && Units.TryGetUnit(skill.CasterId, out Unit caster) &&
                    Units.CanInspect(caster))
                {
                    Node3D shotTarget = null;
                    if (caster.UnitType == UnitCatalog.PilotMarshal && skill.Slot == 0 && skill.TargetId is uint targetId)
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
            case ServerMessage.Wolf:
                if (WolfEffectSnapshot.TryRead(fields, out var wolf) &&
                    Units.TryGetUnit(wolf.UnitId, out Unit wolfUnit) && wolfUnit.UnitType == UnitCatalog.PilotWolf &&
                    Units.CanInspect(wolfUnit))
                {
                    wolfUnit.WolfEffects = wolf;
                    Skills?.HandleWolfEffects(wolf);
                }
                break;
            case ServerMessage.Golem:
                if (GolemEffectSnapshot.TryRead(fields, out var golem) &&
                    Units.TryGetUnit(golem.UnitId, out Unit golemUnit) && golemUnit.UnitType == UnitCatalog.PilotGolem &&
                    Units.CanInspect(golemUnit))
                {
                    golemUnit.GolemEffects = golem;
                    Skills?.HandleGolemEffects(golem);
                }
                break;
            case ServerMessage.Marshal:
                if (MarshalEffectSnapshot.TryRead(fields, out var marshal) &&
                    Units.TryGetUnit(marshal.UnitId,out Unit marshalUnit) && marshalUnit.UnitType==UnitCatalog.PilotMarshal && Units.CanInspect(marshalUnit))
                { marshalUnit.MarshalEffects=marshal;marshalUnit.EffectTick=_serverTick;Skills?.HandleMarshalEffects(marshal); }
                break;
            case ServerMessage.GearRules:
            case ServerMessage.GearXpRule:
            case ServerMessage.GearAddCost:
            case ServerMessage.GearOption:
            case ServerMessage.GearUpgrade:
            case ServerMessage.GearLane:
            case ServerMessage.GearWave:
                if (LocalRole == PlayerRole.Commander) Gears?.HandleMessage(kind, fields);
                break;
            case ServerMessage.GearHeal:
                Units.HandleGearHeal(fields);
                break;
            case ServerMessage.GearArc:
                Units.HandleGearArc(fields);
                break;
            case ServerMessage.Death:
                if (DeathSnapshot.TryRead(fields, out var death)) Units.HandleDeath(death);
                break;
            case ServerMessage.RamImpact:
                if (RamImpactSnapshot.TryRead(fields, out var impact)) Units.HandleRamImpact(impact);
                break;
            case ServerMessage.SiegeState:
                if (SiegeSnapshot.TryRead(fields, out var siege)) Units.HandleSiege(siege);
                break;
            case ServerMessage.Healing:
                if (HealingSnapshot.TryRead(fields, out var healing)) Units.HandleHealing(healing);
                break;
            case ServerMessage.Stock:
                if (!StockSnapshot.TryRead(fields, out var stock)) break;
                Stock?.HandleStock(stock);
                if (LocalRole != PlayerRole.Commander) break;
                Buildings?.HandleCommanderStock(stock);
                Gears?.HandleStock(stock);
                break;
            case ServerMessage.Remove:
                uint removed = fields.UInt();
                if (Skills?.PilotUnitId == removed) Shop?.SetRecall(default);
                Fog?.ForgetBuilding(removed);
                Units.HandleRemove(removed);
                Buildings?.HandleRemove(removed);
                Skills?.HandleRemove(removed, dead: true);
                Teammates?.HandleRemove(removed);
                Fog?.Invalidate();
                Minimap?.Invalidate();
                break;
            case ServerMessage.Hide:
                uint hidden = fields.UInt();
                if (Skills?.PilotUnitId == hidden) Shop?.SetRecall(default);
                Units.HandleHide(hidden);
                Skills?.HandleRemove(hidden, dead: false);
                Fog?.Invalidate();
                Minimap?.Invalidate();
                break;
            case ServerMessage.Err:
                string error = fields.Text();
                if (error.Length == 0) error = Lang.T("요청을 처리할 수 없습니다.");
                Shop?.Notice(error);
                Gears?.HandleError(error);
                Placement?.Notice(error, true);
                GD.Print($"서버 안내: {error}");
                break;
            default:
                GD.Print($"받음: {kind}");
                break;
        }
    }

    // ---- What the server sends many times a second.

    private bool TakesUpdates => Result == null && Map.IsSynchronized;

    public void OnTick(uint tick)
    {
        if (!TakesUpdates) return;
        Units.HandleTick(tick);
        Skills?.HandleTick(tick);
        Teammates?.HandleTick(tick);
        _battleGuide?.HandleTick(tick);
        _serverTick = tick;
        Shop?.SetTick(tick);
        foreach (Unit unit in Units.LiveUnits) unit.EffectTick=tick;
        Gears?.SetTick(tick);
        _tributeView?.SetTick(tick);
        _tributePanel?.SetTick(tick);
        foreach (var nugget in _nuggets.Values) nugget.SetTick(tick);
        foreach (var ether in _ether.Values) ether.SetTick(tick);
        Minimap?.SetEtherTick(tick);
    }

    public void OnTickEnd(uint tick)
    {
        if (TakesUpdates) Units.HandleTickEnd(tick);
    }

    public void OnPosition(uint id, float x, float z)
    {
        if (!TakesUpdates) return;
        Units.HandlePosition(id, x, z);
        Fog?.Invalidate();
        Minimap?.Invalidate();
    }

    public void OnHealth(HealthSnapshot health)
    {
        if (!TakesUpdates) return;
        NotifyAttackAlert(health);
        Units.HandleHealth(health);
        Buildings?.HandleHealth(health);
        Skills?.HandleHealth(health);
        Teammates?.HandleHealth(health);
    }

    public void OnShield(ShieldSnapshot shield)
    {
        if (!TakesUpdates) return;
        Units.HandleShield(shield);
        Buildings?.HandleShield(shield);
        Skills?.HandleShield(shield);
    }

    public void OnMana(ManaSnapshot mana)
    {
        if (!TakesUpdates || !Units.TryGetUnit(mana.Id, out Unit unit) ||
            !UnitCatalog.HasMana(unit.UnitType) || !Units.CanInspect(unit)) return;
        unit.Mana = mana;
        if (!UnitCatalog.IsPilot(unit.UnitType)) return;
        Skills?.ApplyMana(mana.Id, mana.Current, mana.Maximum);
        Teammates?.HandleMana(mana);
    }

    public void OnState(StateSnapshot state)
    {
        if (!TakesUpdates) return;
        Units.HandleState(state);
        Buildings?.HandleState(state);
        Skills?.HandleState(state);
    }

    public void OnStats(StatsSnapshot stats)
    {
        if (!TakesUpdates) return;
        if (Units.TryGetUnit(stats.Id, out Unit unit))
        {
            unit.Stats = stats;
            if (Units.SelectedUnitIds.Contains(stats.Id))
                RefreshAttackRanges();
        }
        if (Buildings != null && Buildings.TryGetBuilding(stats.Id, out Building building)) building.Stats = stats;
        Fog?.Invalidate();
    }

    public void OnControl(ControlSnapshot control)
    {
        if (TakesUpdates) Skills?.HandleControl(control);
    }

    public void OnProduction(ProductionSnapshot production)
    {
        if (TakesUpdates) Buildings?.HandleProduction(production);
    }

    private void SendCommand(ClientCommand command)
    {
        if (!Map.IsSynchronized || Result != null || LocalRole == PlayerRole.Spectator) return;
        _net.Send(command);
        OrderSound.For(command.Kind);
        GD.Print($"전송 요청: {command}");
    }

    private void SetPlayerRole(PlayerRole role, uint? pilotType = null, uint playerId = 0, uint team = 0)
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
        LocalPilotType = role == PlayerRole.Pilot ? pilotType : null;
        if (role == PlayerRole.Pilot)
        {
            Buildings?.ClearSelection();
            Resources?.ClearSelection();
            Placement?.Cancel();
        }
        Units?.SetPilotControl(LocalPilotType);
        Units?.SetSpectator(role == PlayerRole.Spectator);
        Fog?.SetSpectator(role == PlayerRole.Spectator);
        if (_playerInput != null) _playerInput.Spectating = role == PlayerRole.Spectator;
        if (Spectator != null) { Spectator.Visible = role == PlayerRole.Spectator; Spectator.StopFollowing(); }
        if (Details != null) Details.Visible = role is PlayerRole.Commander or PlayerRole.Spectator;
        if (Gears != null)
        {
            Gears.Clear();
            Gears.ConfigureLanes(Map?.LaneNames ?? Array.Empty<string>());
            Gears.SetRole(role == PlayerRole.Commander);
            Commands?.RestartProductionView();
            if (Buildings != null) Gears.SetTeamTier(Buildings.TeamTier(team).Tier);
        }
        if (Stock != null) Stock.Visible = role == PlayerRole.Commander;
        _battleGuide?.SetRole(role, team);
        _guidePilotStart = null;
        ArmyCount?.Clear();
        _firstGuide?.SetRole(role);
        // 숨겨진 명령 패널은 기존 A/S/D 입력 경로를 계속 제공한다.
        if (Commands != null) Commands.Visible = role == PlayerRole.Commander;
        UnitInfo?.SetPilot(LocalPilotType, playerId, team);
        Skills?.SetPilot(LocalPilotType, playerId, team);
        Teammates?.SetLocal(role, playerId, team);
        Shop?.SetRole(role==PlayerRole.Pilot);
        Map?.SetLocalTeam(team);
        Signals?.Clear(); // Signals are moments; a new role or snapshot starts without them.
        Alerts?.Clear();
        _lastHealth.Clear();
        _baseAttacks.Clear();
        _pilotAttacks.Clear();
        Signals?.SetCrateAllowed(role == PlayerRole.Pilot);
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
                u.UnitType is UnitCatalog.Rammer or UnitCatalog.Nailer or UnitCatalog.Ash),
            _ => false,
        };
        if (LocalRole != PlayerRole.Pilot) return false;
        switch (step)
        {
            case 0:
                if (Skills?.PilotUnitId is not uint id || !Units.TryGetUnit(id, out Unit pilot) || pilot.IsDying) return false;
                _guidePilotStart ??= pilot.ServerPosition;
                return pilot.ServerPosition.DistanceTo(_guidePilotStart.Value) > 6;
            case 1:
                return Skills?.Progress is PilotSkillProgressSnapshot progress && progress.Rank(0) + progress.Rank(1) + progress.Rank(2) > 0;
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
    // otherwise danger. Only pilots ask for crates; the server checks the same rules.
    private void RequestSignal(Node3D target, Vector3 point, TeamSignalKind? kind)
    {
        if (LocalRole is not (PlayerRole.Commander or PlayerRole.Pilot)) return;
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
        if (kind == TeamSignalKind.Crate && LocalRole != PlayerRole.Pilot) return;
        SendCommand(Protocol.BuildSignal(kind.Value, point.X, point.Z, targetId));
    }

    private string PlayerName(uint player)
    {
        bool owns = false;
        foreach (Unit unit in Units.LiveUnits)
        {
            if (unit.OwnerId != player) continue;
            if (UnitCatalog.IsPilot(unit.UnitType)) return UnitCatalog.Name(unit.UnitType);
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
    private void HandlePileHit(MessageReader fields)
    {
        fields.UInt();
        Vector3 at = fields.Point();
        if (!fields.Done) return;
        Signals?.Add(new SignalSnapshot(0, TeamSignalKind.Danger, at, 0), Lang.T("자원 더미"));
        Placement?.Notice(Lang.T("자원 더미가 공격받고 있습니다"), true);
        if (LocalRole == PlayerRole.Commander && Alerts != null && _baseAttacks.Hit(at, Alerts.IsOnScreen(at), Sfx.Now)) Sfx.Alert("base-attack");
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
        Sfx.DropWaiting();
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
        if (GodotObject.IsInstanceValid(Gears))
        {
            Gears.CommandRequested -= SendGearCommand;
            Gears.ViewChanged -= OnGearViewChanged;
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
            _playerInput.SkillRequested -= CastPilotSkill;
            if (Skills != null) Skills.UpgradeRequested -= UpgradePilotSkill;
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
        if (GodotObject.IsInstanceValid(Buildings))
        {
            Buildings.SelectionChanged -= DropResourceSelection;
            Buildings.ResearchFinished -= OnResearchFinished;
        }
        if (_net != null)
        {
            _net.MessageReceived -= OnMessage;
            _net.Records = null;
            _net.ConnectionClosed -= OnConnectionClosed;
            _net.Disconnect();
        }
    }
}
