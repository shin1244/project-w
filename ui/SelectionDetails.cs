using Godot;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// 선택 이벤트로 레이아웃을 바꾸고, HP/STATE는 기존 서버 스냅샷에서 읽습니다.
public partial class SelectionDetails : PanelContainer
{
    [Export] public UnitManager Units;
    [Export] public BuildingManager Buildings;
    [Export] public ResourceManager Resources;
    private readonly List<StyleBoxFlat> _styles = new();
    private readonly List<Unit> _selection = new();
    private readonly List<SelectionUnitCard> _cards = new();
    private SelectionPortraits _portraits;
    private Label _title, _healthText, _activity, _extra, _pageText, _productionText, _productionPercent, _carry;
    private HBoxContainer _statsRow, _activityRow, _carryRow;
    private ActivityGlyph _activityGlyph;
    private TextureRect _carryIcon;
    private readonly Dictionary<StatIcon.StatKind, StatIcon> _statIcons = new();
    private Control _empty;
    private HBoxContainer _single, _navigation;
    private GridContainer _grid;
    private TextureRect _portrait;
    private VBoxContainer _production;
    private ProgressBar _productionProgress;
    private HBoxContainer _productionQueue;
    private readonly List<TextureRect> _queuePortraits = new();
    private readonly List<PanelContainer> _queueFrames = new();
    private StyleBoxFlat _queueActive;
    private StyleBoxFlat _cardNormal, _cardHover, _cardPressed;
    private Button _previous, _next;
    private Building _building;
    private ResourceNode _tree;
    private PanelContainer _portraitFrame;
    private int _page, _columns = 1;
    private bool _ready;

    public int PageSize => _columns * 2;
    public int PageCount => Mathf.Max(1, (_selection.Count + PageSize - 1) / PageSize);

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        MouseForcePassScrollEvents = false;
        ClipContents = true;
        var frame = Hud.Casting(13);
        frame.ContentMarginTop = frame.ContentMarginBottom = 10;
        AddThemeStyleboxOverride("panel", frame);
        _cardNormal = Keep(Hud.CellNormal(0));
        _cardHover = Keep(Hud.CellHover(0));
        _cardPressed = Keep(Hud.CellPressed(0));
        _portraits = new SelectionPortraits { Name = "Portraits" };
        AddChild(_portraits);

        var content = new VBoxContainer { Name = "Content", MouseFilter = MouseFilterEnum.Ignore };
        content.AddThemeConstantOverride("separation", 6);
        AddChild(content);
        // The title sits beside the portrait (docs/hud-style.md#선택-정보); the panel holds only what a glance needs.
        _title = Text("", Hud.TitleSize + 3, Hud.Brass);
        _title.Name = "Title";
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var body = new Control
        {
            Name = "Body", CustomMinimumSize = new Vector2(0, 112),
            SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore
        };
        content.AddChild(body);
        var empty = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        body.AddChild(empty);
        empty.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var emptyTitle = Text(Lang.T("선택 없음"), Hud.TitleSize, Hud.Faint);
        emptyTitle.HorizontalAlignment = HorizontalAlignment.Center;
        empty.AddChild(emptyTitle);
        _empty = empty;

        _single = new HBoxContainer { Name = "Single", MouseFilter = MouseFilterEnum.Ignore };
        _single.AddThemeConstantOverride("separation", 14);
        body.AddChild(_single);
        _single.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        // The portrait, and the HP number under it in place of a bar.
        var portraitColumn = new VBoxContainer { Name = "PortraitColumn", MouseFilter = MouseFilterEnum.Ignore };
        portraitColumn.AddThemeConstantOverride("separation", 3);
        _single.AddChild(portraitColumn);
        var portraitFrame = new PanelContainer { CustomMinimumSize = new Vector2(110, 103), MouseFilter = MouseFilterEnum.Ignore };
        var portraitStyle = Keep(Hud.Cell(Hud.IronDeep, Hud.WornBrass, 3));
        portraitStyle.BorderWidthLeft = portraitStyle.BorderWidthTop = portraitStyle.BorderWidthRight = portraitStyle.BorderWidthBottom = 2;
        portraitFrame.AddThemeStyleboxOverride("panel", portraitStyle);
        portraitColumn.AddChild(portraitFrame);
        _portraitFrame = portraitFrame;
        _portrait = new TextureRect
        {
            Name = "Portrait", ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore
        };
        portraitFrame.AddChild(_portrait);
        _healthText = Text("", Hud.BodySize + 1, Hud.Health);
        _healthText.Name = "HealthText";
        _healthText.HorizontalAlignment = HorizontalAlignment.Center;
        _healthText.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;
        _healthText.AddThemeStyleboxOverride("normal", Keep(Hud.Cell(Hud.IronDeep, Hud.EdgeFaint, 1)));
        portraitColumn.AddChild(_healthText);

        var information = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        information.AddThemeConstantOverride("separation", 4);
        _single.AddChild(information);
        var titleRow = new HBoxContainer { Name = "TitleRow", MouseFilter = MouseFilterEnum.Ignore };
        titleRow.AddThemeConstantOverride("separation", 8);
        information.AddChild(titleRow);
        titleRow.AddChild(_title);
        // What it is doing: a glyph and one word.
        _activityRow = new HBoxContainer { Name = "ActivityRow", MouseFilter = MouseFilterEnum.Stop };
        _activityRow.AddThemeConstantOverride("separation", 3);
        titleRow.AddChild(_activityRow);
        _activityGlyph = new ActivityGlyph { Name = "ActivityGlyph", SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _activityRow.AddChild(_activityGlyph);
        _activity = Text("", Hud.BodySize, Hud.Muted);
        _activity.Name = "Activity";
        _activity.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;
        _activityRow.AddChild(_activity);
        // Combat numbers as glyphs; each glyph's tooltip names it.
        _statsRow = new HBoxContainer { Name = "Stats", MouseFilter = MouseFilterEnum.Ignore };
        _statsRow.AddThemeConstantOverride("separation", 10);
        information.AddChild(_statsRow);
        foreach (StatIcon.StatKind kind in new[] { StatIcon.StatKind.Damage, StatIcon.StatKind.Range, StatIcon.StatKind.Interval,
            StatIcon.StatKind.Sight, StatIcon.StatKind.Speed, StatIcon.StatKind.Armor })
        {
            var icon = new StatIcon { Name = kind + "Stat", ValueName = kind.ToString(), Kind = kind,
                ValueSize = Hud.BodySize + 2, MinWidth = kind == StatIcon.StatKind.Interval ? 60 : 50, Ink = Hud.AccentBrass };
            _statsRow.AddChild(icon);
            icon.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            _statIcons[kind] = icon;
        }
        // A worker's load: the resource's picture and the amount.
        _carryRow = new HBoxContainer { Name = "CarryRow", MouseFilter = MouseFilterEnum.Stop };
        _carryRow.AddThemeConstantOverride("separation", 4);
        information.AddChild(_carryRow);
        _carryIcon = new TextureRect
        {
            CustomMinimumSize = new Vector2(20, 20), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore
        };
        _carryRow.AddChild(_carryIcon);
        _carry = Text("", Hud.BodySize + 2, Hud.Text);
        _carry.Name = "Carry";
        _carryRow.AddChild(_carry);
        _production = new VBoxContainer { Name = "Production", MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _production.AddThemeConstantOverride("separation", 3);
        information.AddChild(_production);
        var productionHeader = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _production.AddChild(productionHeader);
        _productionText = Text("", Hud.BodySize, Hud.Text);
        _productionText.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _productionText.VerticalAlignment = VerticalAlignment.Center;
        productionHeader.AddChild(_productionText);
        _productionPercent = Text("", Hud.BodySize, Hud.AccentBrass);
        _productionPercent.Name = "ProductionPercent";
        _productionPercent.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;
        productionHeader.AddChild(_productionPercent);
        _productionProgress = new ProgressBar
        {
            Name = "ProductionProgress", CustomMinimumSize = new Vector2(60, 12),
            ShowPercentage = false, MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        var track = Keep(Hud.Cell(Hud.IronDeep, Hud.WornBrass, 0));
        _productionProgress.AddThemeStyleboxOverride("background", track);
        var fill = Keep(Hud.Fill(Hud.Progress));
        fill.BorderColor = Hud.ActiveGlow;
        fill.BorderWidthTop = 2;
        fill.ExpandMarginLeft = fill.ExpandMarginRight = fill.ExpandMarginTop = fill.ExpandMarginBottom = -1;
        _productionProgress.AddThemeStyleboxOverride("fill", fill);
        _production.AddChild(_productionProgress);
        _productionProgress.Draw += DrawProductionTicks;
        _productionQueue = new HBoxContainer { Name = "Queue", MouseFilter = MouseFilterEnum.Ignore };
        _productionQueue.AddThemeConstantOverride("separation", 4);
        _production.AddChild(_productionQueue);
        _queueActive = Keep(Hud.CellActive(0));
        for (int i = 0; i < ProductionSnapshot.MaxQueue; i++)
        {
            var frameSlot = new PanelContainer { CustomMinimumSize = new Vector2(28, 28), MouseFilter = MouseFilterEnum.Stop };
            frameSlot.AddThemeStyleboxOverride("panel", i == 0 ? _queueActive : _cardNormal);
            var queuePortrait = new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore
            };
            frameSlot.AddChild(queuePortrait);
            int slotIndex = i;
            frameSlot.GuiInput += input =>
            {
                if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
                {
                    frameSlot.AcceptEvent();
                    if (Available(_building) && slotIndex < _building.ProductionJobs.Count)
                        Units.RequestCancelTraining(_building, _building.ProductionJobs[slotIndex].Id);
                }
            };
            _productionQueue.AddChild(frameSlot);
            _queueFrames.Add(frameSlot);
            _queuePortraits.Add(queuePortrait);
        }
        _extra = Text("", Hud.CaptionSize + 1, Hud.Muted);
        _extra.Name = "Extra";
        _extra.MouseFilter = MouseFilterEnum.Stop;
        information.AddChild(_extra);

        _grid = new GridContainer { Name = "UnitGrid", MouseFilter = MouseFilterEnum.Ignore };
        _grid.AddThemeConstantOverride("h_separation", 6);
        _grid.AddThemeConstantOverride("v_separation", 4);
        body.AddChild(_grid);

        // 페이지 이동이 필요할 때만 하단 공간을 사용합니다.
        _navigation = new HBoxContainer
        {
            Name = "Pages", MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd
        };
        content.AddChild(_navigation);
        _previous = PageButton("‹", Lang.T("이전 유닛"), -1);
        _navigation.AddChild(_previous);
        _pageText = Text("", Hud.CaptionSize + 1, Hud.Muted);
        _pageText.CustomMinimumSize = new Vector2(42, 0);
        _pageText.HorizontalAlignment = HorizontalAlignment.Center;
        _navigation.AddChild(_pageText);
        _next = PageButton("›", Lang.T("다음 유닛"), 1);
        _navigation.AddChild(_next);
        if (GodotObject.IsInstanceValid(Units)) Units.SelectionChanged += RefreshSelection;
        if (GodotObject.IsInstanceValid(Buildings))
        {
            Buildings.SelectionChanged += RefreshSelection;
            Buildings.ProductionChanged += RefreshValues;
        }
        if (GodotObject.IsInstanceValid(Resources)) Resources.SelectionChanged += RefreshSelection;
        Resized += RefreshColumns;
        _ready = true;
        RefreshColumns();
        RefreshSelection();
    }

    private void RefreshSelection()
    {
        _selection.Clear();
        if (GodotObject.IsInstanceValid(Units))
            foreach (uint id in Units.SelectedUnitIds)
                if (Units.TryGetUnit(id, out Unit unit) && Available(unit)) _selection.Add(unit);
        if (_selection.Count == 0 && GodotObject.IsInstanceValid(Units) && Units.CanInspect(Units.InspectedUnit))
            _selection.Add(Units.InspectedUnit);
        _selection.Sort((left, right) => left.UnitType == right.UnitType
            ? left.UnitId.CompareTo(right.UnitId) : left.UnitType.CompareTo(right.UnitType));
        _building = GodotObject.IsInstanceValid(Buildings) && Available(Buildings.SelectedBuilding)
            ? Buildings.SelectedBuilding : null;
        _tree = _selection.Count == 0 && _building == null && GodotObject.IsInstanceValid(Resources) &&
            Available(Resources.SelectedResource) ? Resources.SelectedResource : null;
        _page = Mathf.Clamp(_page, 0, PageCount - 1);
        bool multiple = _selection.Count > 1;
        _empty.Visible = _selection.Count == 0 && _building == null && _tree == null;
        _portraitFrame.Visible = _tree == null;
        _single.Visible = !multiple && !_empty.Visible;
        _grid.Visible = multiple;
        _navigation.Visible = multiple && PageCount > 1;
        if (multiple)
        {
            FillPage();
        }
        else
        {
            ClearCards();
            if (_selection.Count == 1)
            {
                Unit unit = _selection[0];
                _title.Text = UnitName(unit.UnitType);
                _portrait.Texture = _portraits.GetPortrait(UnitScene(unit.UnitType), unit.Team != Units.DisplayTeam);
            }
            else if (_building != null)
            {
                bool enemy = GodotObject.IsInstanceValid(Units) && Units.DisplayTeam != 0 && _building.SideId != Units.DisplayTeam;
                _title.Text = BuildingCatalog.Name(_building.BuildingType);
                _portrait.Texture = _portraits.GetPortrait(Buildings.SceneFor(_building.BuildingType), enemy);
            }
            else if (_tree != null)
            {
                _title.Text = Lang.T("나무");
                _portrait.Texture = null;
            }
            else
            {
                _title.Text = "";
                _portrait.Texture = null;
            }
        }
        RefreshValues();
        SetProcess(!_empty.Visible);
    }

    public override void _Process(double delta) => RefreshValues();

    private void RefreshValues()
    {
        _production.Visible = false;
        if (_selection.Count > 1)
        {
            foreach (SelectionUnitCard card in _cards)
                if (Units.TryGetUnit(card.UnitId, out Unit unit) && Available(unit)) card.Refresh(unit);
            return;
        }
        Unit single = _selection.Count == 1 ? _selection[0] : null;
        HealthBar health;
        if (Available(single))
        {
            health = single.HealthBar;
            _activityGlyph.Activity = single.HasServerState ? single.State.Activity : null;
            SetText(_activity, single.UnitType == UnitCatalog.SiegeRam ? Lang.T("자동 행군") :
                single.HasServerState ? ActivityName(single.State, true) : "");
            _activityRow.TooltipText = UnitCatalog.Description(single.UnitType);
            ShowCarry(single);
            SetText(_extra, single.UnitType == UnitCatalog.SteamArtillery ? SiegeText(single) :
                single.UnitType == UnitCatalog.Knight ? KnightChargeText(single) : "");
            _extra.TooltipText = single.UnitType == UnitCatalog.Knight && Buildings?.KnightResearch(single.Team) is KnightResearchSnapshot research
                ? CommandPanel.KnightResearchDescription(research) : "";
            ShowStats(single.Stats, true);
        }
        else if (Available(_building))
        {
            health = _building.HealthBar;
            _activityRow.TooltipText = "";
            _carryRow.Visible = false;
            _activityGlyph.Activity = _building.IsUnderConstruction ? UnitActivity.Build
                : _building.IsDefense && _building.HasServerState ? _building.State.Activity : null;
            SetText(_activity, _building.IsUnderConstruction ? Lang.F("공사 중   {0}%", _building.ConstructionPercent) :
                _building.IsDefense && _building.HasServerState ? ActivityName(_building.State, true) : "");
            SetText(_extra, _building.IsUnderConstruction && _building.SideId == Units.LocalTeam
                ? Lang.T("노동자를 선택하고 우클릭하여 이어 짓기") :
                _building.BuildingType == BuildingCatalog.ResearchLab ? KnightResearchText(_building.SideId) + "\n" + ItemResearchText(_building.SideId) +
                    "\n" + FlameResearchText(_building.SideId) :
                _building.SideId != Units.LocalTeam ? "" :
                _building.BuildingType == BuildingCatalog.Tunnel ? TunnelText(_building) :
                _building.BuildingType == BuildingCatalog.CoalDrill ? Lang.T("노동자 우클릭: 목재 채집 (줄지 않음)") : "");
            _extra.TooltipText = _building.BuildingType == BuildingCatalog.ResearchLab && Buildings.KnightResearch(_building.SideId) is KnightResearchSnapshot research
                ? CommandPanel.KnightResearchDescription(research) +
                    (Buildings.ItemResearch(_building.SideId) is ItemResearchSnapshot discount ? "\n" + CommandPanel.ItemResearchDescription(discount) : "") +
                    (Buildings.FlameResearch(_building.SideId) is FlameResearchSnapshot flame ? "\n" + CommandPanel.FlameResearchDescription(flame) : "")
                : _building.BuildingType == BuildingCatalog.Tunnel && Buildings.TunnelPartner(_building) != null
                    ? Lang.T("짝 땅굴 연결됨 · 유닛 우클릭: 짝 옆으로 이동 · 한쪽이 무너지면 함께 무너짐") : "";
            // The flag on the ground shows a rally; the title names it only once one is set.
            string rallyText = _building.IsProducer && _building.SideId == Units.LocalTeam && _building.Rally is RallySnapshot r ?
                " · " + (r.ResourceId != 0 ? Lang.T("랠리: 자동 채집") : Lang.T("랠리: 이동")) : "";
            string tierText = _building.IsDefense ? " · " + Lang.F("{0}티어", Buildings.TeamTier(_building.SideId).Tier) : "";
            SetText(_title, BuildingCatalog.Name(_building.BuildingType) + tierText + rallyText);
            ShowStats(_building.Stats, false);
            RefreshProduction();
            // Research and tier upgrades hide the queue; its empty row would still keep the gap beside the bar.
            _productionQueue.Visible = _queueFrames[0].Visible;
        }
        else if (Available(_tree))
        {
            // A tree shows only what is left to gather; the server's TREE line keeps it current.
            SetText(_healthText, Lang.F("남은 채집량   {0}", _tree.Amount));
            _healthText.AddThemeColorOverride("font_color", Hud.Text);
            _activityRow.Visible = _extra.Visible = _statsRow.Visible = _carryRow.Visible = false;
            return;
        }
        else return;
        _activityRow.Visible = _activity.Text.Length > 0;
        _extra.Visible = _extra.Text.Length > 0;
        SetText(_healthText, HealthText(health));
        // No bar: the number itself turns from green to amber to red.
        _healthText.AddThemeColorOverride("font_color", health.MaxHP > 0 ? HealthColor(health.Ratio) : Hud.Text);
    }

    private void SetProgress(double percent)
    {
        _productionProgress.Value = percent;
        SetText(_productionPercent, $"{percent:0}%");
    }

    private void DrawProductionTicks()
    {
        Vector2 size = _productionProgress.Size;
        for (float x = 10; x < size.X - 3; x += 10)
            _productionProgress.DrawLine(new Vector2(x, 2), new Vector2(x, size.Y - 2), new Color("130e0877"));
        _productionProgress.DrawLine(new Vector2(2, 3), new Vector2(size.X - 2, 3), new Color("ffdfa933"));
    }

    // Stats the server sent, as glyphs; ones that do not apply are hidden rather than dashed.
    private void ShowStats(StatsSnapshot? snapshot, bool mobile)
    {
        _statsRow.Visible = snapshot.HasValue;
        if (snapshot is not StatsSnapshot s) return;
        string F(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
        bool attacks = s.Interval > 0;
        // Six values on mobile units must fit beside the portrait. Buildings have at most four.
        int gap = mobile && attacks ? 4 : 18;
        if (_statsRow.GetThemeConstant("separation") != gap)
            _statsRow.AddThemeConstantOverride("separation", gap);
        void Show(StatIcon.StatKind kind, bool visible, string value, string name)
        {
            StatIcon icon = _statIcons[kind];
            icon.Visible = visible;
            if (visible) icon.SetValue(value, name + " " + value);
        }
        Show(StatIcon.StatKind.Damage, attacks, HealthDisplay.Whole(s.Damage).ToString(CultureInfo.InvariantCulture), Lang.T("공격력"));
        Show(StatIcon.StatKind.Range, attacks, F(s.Range), Lang.T("사거리"));
        Show(StatIcon.StatKind.Interval, attacks, F(s.Interval) + "s", Lang.T("공격 간격"));
        Show(StatIcon.StatKind.Sight, true, F(s.Sight), Lang.T("시야"));
        Show(StatIcon.StatKind.Speed, mobile, F(s.Speed), Lang.T("이동 속도"));
        Show(StatIcon.StatKind.Armor, mobile, F(s.Armor), Lang.T("방어력"));
    }

    // A worker shows its load as the resource's picture and the amount.
    private void ShowCarry(Unit unit)
    {
        _carryRow.Visible = unit.UnitType == 0;
        if (!_carryRow.Visible) return;
        bool oil = unit.HasServerState && unit.State.CarryType == ResourceType.Oil;
        _carryIcon.Texture = GD.Load<Texture2D>(oil ? "res://ui/icons/oil.svg" : "res://ui/icons/wood.svg");
        SetText(_carry, unit.HasServerState ? unit.State.Carrying.ToString(CultureInfo.InvariantCulture) : "—");
        _carryRow.TooltipText = !unit.HasServerState ? Lang.T("운반 중인 자원   —")
            : oil ? Lang.F("운반 중인 기름   {0}", unit.State.Carrying) : Lang.F("운반 중인 목재   {0}", unit.State.Carrying);
    }

    // The server's TUNNEL_LINK decides the pair; this only reads it.
    private string TunnelText(Building tunnel) => Buildings.TunnelPartner(tunnel) == null
        ? Units.CommanderControl ? Lang.T("출구 없음 · Q: 출구 설치") : Lang.T("출구 없음")
        : Lang.T("짝 땅굴 연결됨");

    private void RefreshProduction()
    {
        if (_building.BuildingType == BuildingCatalog.Forge && !_building.IsUnderConstruction &&
            Buildings.KnightPlate(_building.SideId) is { Researching: true } plate && plate.ForgeId == _building.BuildingId)
        {
            _production.Visible = true;
            SetText(_productionText, Lang.F("{0} 강화 연구 · {1:0}초 남음", UnitCatalog.Name(UnitCatalog.Knight), plate.Remaining));
            SetProgress(plate.Percent);
            foreach (var frame in _queueFrames) frame.Visible = false;
            return;
        }
        if (_building.BuildingType == BuildingCatalog.ResearchLab && !_building.IsUnderConstruction &&
            Buildings.KnightResearch(_building.SideId) is { Researching: true } research && research.LabId == _building.BuildingId)
        {
            _production.Visible = true;
            SetText(_productionText, Lang.F("와이어 돌진 연구 · {0:0}초 남음", research.Remaining));
            SetProgress(research.Percent);
            foreach (var frame in _queueFrames) frame.Visible = false;
            return;
        }
        if (_building.BuildingType == BuildingCatalog.ResearchLab && !_building.IsUnderConstruction &&
            Buildings.ItemResearch(_building.SideId) is { Researching: true } discount && discount.LabId == _building.BuildingId)
        {
            _production.Visible = true;
            SetText(_productionText, Lang.F("아이템 할인 연구 · {0:0}초 남음", discount.Remaining));
            SetProgress(discount.Progress);
            foreach (var frame in _queueFrames) frame.Visible = false;
            return;
        }
        if (_building.BuildingType == BuildingCatalog.ResearchLab && !_building.IsUnderConstruction &&
            Buildings.FlameResearch(_building.SideId) is { Researching: true } flame && flame.LabId == _building.BuildingId)
        {
            _production.Visible = true;
            SetText(_productionText, Lang.F("{0} 가속 연구 · {1:0}초 남음", UnitCatalog.Name(UnitCatalog.FlameAutomaton), flame.Remaining));
            SetProgress(flame.Progress);
            foreach (var frame in _queueFrames) frame.Visible = false;
            return;
        }
        if (Buildings.IsTownHallUpgrading(_building))
        {
            var state = Buildings.TeamTier(_building.SideId);
            _production.Visible = true;
            SetText(_productionText, Lang.F("{0} → {1}티어 업그레이드 · {2:0}초 남음", state.Tier, state.TargetTier, state.Remaining));
            SetProgress(state.Percent);
            foreach (var frame in _queueFrames) frame.Visible = false;
            return;
        }
        foreach (var frame in _queueFrames) frame.Visible = true;
        if (_building.SideId != Units.LocalTeam || _building.IsUnderConstruction || _building.ProductionQueue.Count == 0) return;
        _production.Visible = true;
        int count = _building.ProductionQueue.Count;
        string name = UnitName(_building.ProductionQueue[0]);
        string phase = !FrontInside(_building) ? Lang.T("노동자 오는 중") : _building.ProductionPercent == 100 ? Lang.T("출구 대기") :
            InstantUnit(_building.ProductionQueue[0]) ? (_building.ProductionPercent > 0 ? Lang.T("건물 재정비") : Lang.T("자원 오는 중")) : Lang.T("생산 중");
        SetText(_productionText, $"{name} · {phase}   {count} / {ProductionSnapshot.MaxQueue}");
        SetProgress(_building.ProductionPercent);
        for (int i = 0; i < _queuePortraits.Count; i++)
        {
            bool occupied = i < count;
            _queuePortraits[i].Texture = occupied ? _portraits.GetPortrait(UnitScene(_building.ProductionQueue[i])) : null;
            bool canCancel = occupied && Units.CanCancelTraining(_building, _building.ProductionJobs[i].Id);
            _queueFrames[i].MouseDefaultCursorShape = canCancel ? CursorShape.PointingHand : CursorShape.Arrow;
            bool walking = occupied && i < _building.ProductionJobs.Count && !_building.ProductionJobs[i].Inside;
            string place = walking ? Lang.T("노동자 오는 중") : i == 0 ? Lang.T("생산 중") : Lang.F("대기 {0}", i);
            _queuePortraits[i].Modulate = walking ? new Color(1, 1, 1, .45f) : Colors.White;
            _queueFrames[i].TooltipText = occupied ? $"{place} · {UnitName(_building.ProductionQueue[i])}" +
                (canCancel ? "\n" + Lang.T("클릭하여 취소 · 지불 비용 75% 반환") : "") : Lang.T("빈 생산 슬롯");
        }
    }

    // The worker for the front order may still be on its way; nothing is produced until it is inside.
    private static bool FrontInside(Building building) => building.ProductionJobs.Count == 0 || building.ProductionJobs[0].Inside;

    // Army units have no production time (TRAIN_DEF seconds 0): once inside, the bar is the building's rest
    // after the last unit, or empty while the cost loads are still on their way.
    private bool InstantUnit(uint type) => GodotObject.IsInstanceValid(Buildings) && Buildings.TrainingTerms(type) is TrainingDefinition d && d.Seconds <= 0;

    private void RefreshColumns()
    {
        if (!_ready) return;
        int columns = Mathf.Clamp((int)((Size.X - 24 + 6) / 66), 1, 16);
        if (columns == _columns) return;
        int firstIndex = _page * PageSize;
        _columns = columns;
        _page = Mathf.Clamp(firstIndex / PageSize, 0, PageCount - 1);
        if (_selection.Count > 1) FillPage();
    }

    private void FillPage()
    {
        ClearCards();
        _grid.Columns = _columns;
        foreach (Unit unit in _selection.Skip(_page * PageSize).Take(PageSize))
        {
            var card = new SelectionUnitCard
            {
                Name = $"Unit{unit.UnitId}", CustomMinimumSize = new Vector2(60, 64),
                FocusMode = FocusModeEnum.None, MouseFilter = MouseFilterEnum.Stop,
                MouseForcePassScrollEvents = false, MouseDefaultCursorShape = CursorShape.PointingHand
            };
            card.AddThemeStyleboxOverride("normal", _cardNormal);
            card.AddThemeStyleboxOverride("hover", _cardHover);
            card.AddThemeStyleboxOverride("pressed", _cardPressed);
            card.Bind(unit, _portraits.GetPortrait(UnitScene(unit.UnitType)));
            uint id = unit.UnitId;
            // MouseButton의 수정키를 그대로 사용해 GUI 입력과 선택을 같은 프레임에 처리합니다.
            card.GuiInput += input =>
            {
                if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } mouse)
                {
                    card.AcceptEvent();
                    Units.SelectFromPortrait(id, mouse.ShiftPressed, mouse.CtrlPressed);
                }
            };
            _grid.AddChild(card);
            _cards.Add(card);
        }
        _navigation.Visible = PageCount > 1;
        _pageText.Text = $"{_page + 1} / {PageCount}";
        _previous.Disabled = _page == 0;
        _next.Disabled = _page >= PageCount - 1;
    }

    private void ClearCards()
    {
        foreach (SelectionUnitCard card in _cards) { _grid.RemoveChild(card); card.QueueFree(); }
        _cards.Clear();
    }

    private PackedScene UnitScene(uint type) => Units.SceneFor(type);

    private Button PageButton(string text, string tooltip, int direction)
    {
        var button = new Button
        {
            Text = text, TooltipText = tooltip, CustomMinimumSize = new Vector2(28, 24),
            FocusMode = FocusModeEnum.None, MouseFilter = MouseFilterEnum.Stop, MouseForcePassScrollEvents = false
        };
        button.AddThemeStyleboxOverride("normal", _cardNormal);
        button.AddThemeStyleboxOverride("hover", _cardHover);
        button.AddThemeStyleboxOverride("pressed", _cardPressed);
        button.AddThemeStyleboxOverride("disabled", _cardNormal);
        button.Pressed += () => { _page = Mathf.Clamp(_page + direction, 0, PageCount - 1); FillPage(); };
        return button;
    }

    private static Label Text(string value, int size, Color color)
    {
        var label = new Label { Text = value, MouseFilter = MouseFilterEnum.Ignore, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        Hud.Paint(label, size, color);
        return label;
    }

    private StyleBoxFlat Keep(StyleBoxFlat style)
    {
        _styles.Add(style);
        return style;
    }

    private static void SetText(Label label, string text) { if (label.Text != text) label.Text = text; }
    private static bool Available(Node node) => GodotObject.IsInstanceValid(node) && node.IsInsideTree() && !node.IsQueuedForDeletion() && node is not Unit { IsDying: true };
    public static string UnitName(uint type) => UnitCatalog.Name(type);
    public static string HealthText(HealthBar health) => HealthDisplay.Text(health.CurrentHP, health.MaxHP, health.Shield);
    public static Color HealthColor(float ratio) => Hud.HealthColor(ratio);
    private static string SiegeText(Unit unit)
    {
        if (unit.Siege is not SiegeSnapshot state) return Lang.T("공성 상태   —");
        return state.Mode switch
        {
            SiegeMode.Mobile => Lang.T("이동 모드"),
            SiegeMode.Deployed => Lang.T("공성 모드 · 이동 불가"),
            SiegeMode.Deploying => Lang.F("전개 중   {0:0}%", state.DeploymentAt(unit.EffectTick) * 100),
            SiegeMode.Packing => Lang.F("전개 해제 중   {0:0}%", (1 - state.DeploymentAt(unit.EffectTick)) * 100),
            _ => ""
        };
    }

    private string KnightResearchText(uint team) => Buildings?.KnightResearch(team) switch
    {
        { Unlocked: true } => Lang.T("와이어 돌진 · 자동 발동"),
        { Researching: true } state => Lang.F("와이어 돌진 · 연구 중 {0:0}초", state.Remaining),
        KnightResearchSnapshot => Lang.T("와이어 돌진 · 기술연구소 연구 필요"),
        _ => Lang.T("와이어 돌진 · 정보 수신 대기")
    };

    private string FlameResearchText(uint team) => Buildings?.FlameResearch(team) switch
    {
        { Unlocked: true } state => Lang.F("{0} 가속 · 이동 속도 +{1}%", UnitCatalog.Name(UnitCatalog.FlameAutomaton), state.Percent),
        { Researching: true } state => Lang.F("{0} 가속 · 연구 중 {1:0}초", UnitCatalog.Name(UnitCatalog.FlameAutomaton), state.Remaining),
        FlameResearchSnapshot => Lang.F("{0} 가속 · 연구 전", UnitCatalog.Name(UnitCatalog.FlameAutomaton)),
        _ => Lang.F("{0} 가속 · 정보 수신 대기", UnitCatalog.Name(UnitCatalog.FlameAutomaton))
    };

    private string ItemResearchText(uint team) => Buildings?.ItemResearch(team) switch
    {
        { Unlocked: true } state => Lang.F("아이템 할인 · 영웅 아이템 {0}% 할인 중", state.Percent),
        { Researching: true } state => Lang.F("아이템 할인 · 연구 중 {0:0}초", state.Remaining),
        ItemResearchSnapshot => Lang.T("아이템 할인 · 연구 전"),
        _ => Lang.T("아이템 할인 · 정보 수신 대기")
    };

    private string KnightChargeText(Unit unit)
    {
        if (unit.KnightCharge is not KnightChargeSnapshot charge)
            return Buildings?.KnightResearch(unit.Team) is { Unlocked: false } ? KnightResearchText(unit.Team) : Lang.T("와이어 돌진 · 정보 수신 대기");
        if (!charge.Enabled) return KnightResearchText(unit.Team);
        if (charge.ActiveAt(unit.EffectTick)) return Lang.T("와이어 돌진 · 돌진 중");
        if (charge.IsReadyAt(unit.EffectTick)) return Lang.T("와이어 돌진 · 준비");
        double seconds = (charge.ReadyTick - unit.EffectTick) / (double)InterpolationClock.TickRate;
        return Lang.F("와이어 돌진 · 재사용 {0:0}초", System.Math.Ceiling(seconds));
    }

    public static string ActivityText(UnitState state, bool known) => Lang.F("상태   {0}", ActivityName(state, known));

    // The activity alone, for places that print their own label.
    public static string ActivityName(UnitState state, bool known) => !known ? "—" : state.Activity switch
    {
        UnitActivity.Gather => Lang.T("채집 중"), UnitActivity.Attack => Lang.T("공격 중"),
        UnitActivity.Guard => Lang.T("경계 중"),
        UnitActivity.Hold => Lang.T("위치 사수"),
        UnitActivity.Dash => Lang.T("돌진 중"), UnitActivity.Stun => Lang.T("기절"),
        UnitActivity.Channel => Lang.T("마석 수집 중"),
        UnitActivity.Inside => Lang.T("시추탑 안"),
        UnitActivity.Build => Lang.T("건설 중"), _ => Lang.T("대기 / 이동")
    };

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouse) AcceptEvent();
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(Units)) Units.SelectionChanged -= RefreshSelection;
        if (GodotObject.IsInstanceValid(Buildings))
        {
            Buildings.SelectionChanged -= RefreshSelection;
            Buildings.ProductionChanged -= RefreshValues;
        }
        if (GodotObject.IsInstanceValid(Resources)) Resources.SelectionChanged -= RefreshSelection;
        Resized -= RefreshColumns;
        foreach (StyleBoxFlat style in _styles) style.Dispose();
        _styles.Clear();
    }
}
