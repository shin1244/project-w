using Godot;

// 건물 미리보기는 미리 저장한 투명 이미지를 사용하며 실제 Building·충돌·체력·시야에는 등록하지 않습니다.
public partial class BuildingPlacement : Node3D
{
    [Export] public MapWorld Map;
    [Export] public UnitManager Units;
    [Export] public BuildingManager Buildings;
    [Export] public Camera3D Camera;
    [Export] public Label Status;
    public bool Active { get; private set; }
    public bool CanPlace { get; private set; }
    public string BlockReason { get; private set; }
    public Vector3 PlacementPosition { get; private set; }
    // 지휘관 생산 패널에서 연 건설·길은 고른 유닛과 상관없이 작업판에 맡깁니다.
    public bool BoardWork { get; set; }
    private PlacementPreviewImage _preview;
    private Vector2 _footprint;
    private uint _type, _worker, _tunnel; // _tunnel: the tunnel whose exit is being placed, or 0 for a worker's BUILD.
    private double _noticeTime;
    private static readonly Plane Ground = new(Vector3.Up, 0);

    public override void _Ready()
    {
        Units.SelectionChanged += ValidateWorker;
        if (GodotObject.IsInstanceValid(Buildings)) Buildings.SelectionChanged += ValidateWorker;
        var canvas = new CanvasLayer { Name = "PreviewCanvas", Layer = 0 };
        AddChild(canvas);
        _preview = new PlacementPreviewImage { Name = "BuildPreview" };
        canvas.AddChild(_preview);
        if (Status != null)
        {
            Status.MouseFilter = Control.MouseFilterEnum.Ignore;
            Status.AddThemeConstantOverride("outline_size", 5);
            Status.AddThemeColorOverride("font_outline_color", new Color("101820"));
            Status.Hide();
        }
    }

    // 노동자를 골랐으면 그 노동자가, 아니면 작업판이 가까운 노동자를 골라 짓습니다(지휘관만).
    public bool Begin(uint type)
    {
        Cancel();
        if (!Map.IsSynchronized || !TryBoardWorker(out uint worker))
        {
            Notice(Lang.T("지휘관만 건설을 맡길 수 있습니다."), true);
            return false;
        }
        if (!BuildingCatalog.IsPlayerBuildable(type) || !_preview.Select(type, out _footprint)) return false;
        if (Buildings.BuildingRequirementBlockReason(type) is string reason)
        {
            Notice(reason, true);
            return false;
        }
        Active = true;
        _type = type;
        _worker = worker;
        _tunnel = 0;
        UpdatePreview(GetViewport().GetMousePosition());
        return true;
    }

    // A tunnel's exit uses the same footprint preview, but no worker: the selected tunnel opens it (TUNNEL_EXIT).
    public bool BeginTunnelExit(Building tunnel)
    {
        Cancel();
        if (!Map.IsSynchronized || !Units.CanOpenTunnelExit(tunnel) || !_preview.Select(BuildingCatalog.Tunnel, out _footprint))
            return false;
        Active = true;
        _type = BuildingCatalog.Tunnel;
        _worker = 0;
        _tunnel = tunnel.BuildingId;
        UpdatePreview(GetViewport().GetMousePosition());
        return true;
    }

    public override void _Process(double delta)
    {
        UpdateZoneEmphasis();
        if (Active)
        {
            if (!Map.IsSynchronized || !SourceAvailable()) { Cancel(); return; }
            UpdatePreview(GetViewport().GetMousePosition()); // 카메라 이동/줌·새 장애물도 반영합니다.
        }
        else if (_noticeTime > 0)
        {
            _noticeTime -= delta;
            if (_noticeTime <= 0) Status?.Hide();
        }
    }

    public void UpdatePreview(Vector2 screenPosition)
    {
        if (!Active) return;
        CanPlace = false;
        if (_zoneTool) { UpdateZonePreview(screenPosition); return; }
        if (_jobCancel) { UpdateJobCancelPreview(screenPosition); return; }
        if (!GodotObject.IsInstanceValid(Camera) || !GetViewport().GetVisibleRect().HasPoint(screenPosition) ||
            GetViewport().GuiGetHoveredControl() != null ||
            Ground.IntersectsRay(Camera.ProjectRayOrigin(screenPosition), Camera.ProjectRayNormal(screenPosition)) is not Vector3 point)
        {
            _preview.Hide();
            BlockReason = Lang.T("전장에서 건설 위치를 선택하세요.");
            SetStatus(BlockReason, false);
            return;
        }
        PlacementPosition = PlacementRules.Snap(Map, point, _footprint, _type);
        BlockReason = (_tunnel == 0 ? Buildings.BuildingRequirementBlockReason(_type) : null) ??
            PlacementRules.Check(Map, Buildings, Units, PlacementPosition, _footprint, _type);
        CanPlace = BlockReason == null;
        _preview.Update(Camera, PlacementPosition, CanPlace);
        string action = _tunnel == 0 ? Lang.F("{0} 배치 · 좌클릭: 건설", BuildingName) : Lang.F("{0} 출구 배치 · 좌클릭: 설치", BuildingName);
        SetStatus(CanPlace ? Lang.F("{0} · 우클릭/Esc: 취소", action) : Lang.F("건설 불가: {0}", BlockReason), !CanPlace);
    }

    public bool TryPlace(Vector2 screenPosition)
    {
        if (!Active) return false;
        if (!Map.IsSynchronized || !SourceAvailable()) { Cancel(); return false; }
        if (_zoneTool) return TryPlaceZone(screenPosition);
        if (_jobCancel) return TryCancelJob(screenPosition);
        UpdatePreview(screenPosition); // 클릭 순간의 장애물/위치로 다시 검사합니다.
        if (!CanPlace) return false;
        bool exit = _tunnel != 0;
        bool sent = exit ? Units.RequestTunnelExit(Buildings.SelectedBuilding, PlacementPosition) :
            Units.RequestBuild(_type, PlacementPosition, _worker);
        if (!sent) { Cancel(); return false; }
        string name = BuildingName;
        Cancel();
        Notice(exit ? Lang.F("{0} 출구 설치를 요청했습니다.", name) : Lang.F("{0} 건설을 요청했습니다.", name), false);
        return true;
    }

    private string BuildingName => BuildingCatalog.Name(_type);
    private bool SourceAvailable() => _zoneTool || _jobCancel ? Units.CommanderControl : _tunnel != 0
        ? Buildings.SelectedBuilding is Building tunnel && tunnel.BuildingId == _tunnel && Units.CanOpenTunnelExit(tunnel)
        : WorkerAvailable();

    private bool WorkerAvailable()
    {
        if (_worker == 0) return Units.CommanderControl; // 작업판에 맡기는 중
        if (!Units.TryGetUnit(_worker, out Unit worker) || worker.UnitType != 0 || !Units.CanControl(worker)) return false;
        foreach (uint id in Units.SelectedUnitIds) if (id == _worker) return true;
        return false;
    }

    // 고른 내 노동자, 없으면 0(작업판). 지휘관이 아니면 false
    private bool TryBoardWorker(out uint worker)
    {
        // 노동자가 아닌 유닛만 골랐을 때는 열지 않습니다. 아무것도 고르지 않은 지휘관은 작업판(0)에 맡깁니다.
        worker = 0;
        if (BoardWork && Units.CommanderControl) return true;
        worker = Units.TryGetSelectedWorker(out Unit selected) ? selected.UnitId : 0;
        return worker != 0 || Units.CommanderControl && Units.SelectedUnitIds.Count == 0;
    }

    private bool GroundPoint(Vector2 screenPosition, out Vector3 point)
    {
        point = default;
        if (!GodotObject.IsInstanceValid(Camera) || !GetViewport().GetVisibleRect().HasPoint(screenPosition) ||
            GetViewport().GuiGetHoveredControl() != null ||
            Ground.IntersectsRay(Camera.ProjectRayOrigin(screenPosition), Camera.ProjectRayNormal(screenPosition)) is not Vector3 hit)
            return false;
        point = hit;
        return true;
    }

    private void ValidateWorker() { if (Active && !SourceAvailable()) Cancel(); }

    public void Cancel()
    {
        Active = false;
        EndZone();
        EndJobCancel();
        _preview?.Hide();
        CanPlace = false;
        BlockReason = null;
        _noticeTime = 0;
        Status?.Hide();
    }

    private void SetStatus(string text, bool error)
    {
        if (Status == null) return;
        Status.Text = text;
        Status.Modulate = error ? new Color("ff9382") : Hud.BrassLight;
        Status.Show();
    }

    public void Notice(string text, bool error)
    {
        SetStatus(text, error);
        _noticeTime = 3;
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(Units)) Units.SelectionChanged -= ValidateWorker;
        if (GodotObject.IsInstanceValid(Buildings)) Buildings.SelectionChanged -= ValidateWorker;
    }
}
