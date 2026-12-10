using Godot;

// 구역 도구: C(구역)를 누른 뒤 땅을 눌러 끌고 놓으면 그 칸 사각형을 LOG_ZONE(채집)·CLEAR_ZONE(벌목)·
// STORE_ZONE(저장)으로 보냅니다. 도구를 쥔 채 C를 다시 누르면 채집 → 벌목 → 저장 → 채집 순서로 종류가 바뀌고,
// 다음에 집을 때는 마지막 종류로 시작합니다.
// 같은 종류의 구역 칸에서 끌기 시작하면 빼고, 아니면 더합니다(다른 종류 칸은 덮어씁니다). 도구는 우클릭·Esc까지
// 계속 쥐고 있습니다. 구역은 서버가 정합니다.
public partial class BuildingPlacement
{
    public bool PlacingZone => Active && _zoneTool;
    public bool ZoneStrokeRemoves => _zoneRemoves;
    public ZoneKind ZoneTool => _zoneKind;
    private bool _zoneTool, _zoneRemoves, _zoneEmphasis;
    private ZoneKind _zoneKind = ZoneKind.Gather;
    private Vector2I? _zoneAnchor;
    private Rect2I _zoneRect;

    public bool BeginZone(bool nextKind = false)
    {
        ZoneKind kind = nextKind || PlacingZone ? NextZone(_zoneKind) : _zoneKind;
        Cancel();
        if (!Map.IsSynchronized || !Units.CommanderControl)
        {
            Notice(Lang.T("지휘관만 구역을 정할 수 있습니다."), true);
            return false;
        }
        _zoneKind = kind;
        Active = true;
        _zoneTool = true;
        _worker = _tunnel = 0;
        UpdatePreview(GetViewport().GetMousePosition());
        return true;
    }

    // 왼쪽 버튼을 누른 칸이 사각형의 한 모서리입니다. 그 칸이 구역이면 이번 끌기는 해제입니다.
    public void StartZoneStroke(Vector2 screenPosition)
    {
        if (!PlacingZone || !GroundPoint(screenPosition, out Vector3 point)) return;
        Vector2I cell = CellAt(point);
        _zoneAnchor = cell;
        _zoneRemoves = Map.ZoneAt(cell.X, cell.Y) == _zoneKind;
        UpdatePreview(screenPosition);
    }

    private void UpdateZonePreview(Vector2 screenPosition)
    {
        _preview.Hide();
        LoggingZones layer = Map.ZoneLayer(_zoneKind);
        if (!GroundPoint(screenPosition, out Vector3 point))
        {
            layer?.ClearPreview();
            BlockReason = Lang.T("전장에서 구역을 그을 곳을 선택하세요.");
            SetStatus(BlockReason, false);
            return;
        }
        Vector2I end = CellAt(point);
        Vector2I start = _zoneAnchor ?? end;
        Vector2I lo = new(Mathf.Max(0, Mathf.Min(start.X, end.X)), Mathf.Max(0, Mathf.Min(start.Y, end.Y)));
        Vector2I hi = new(Mathf.Min(Map.GridSize.X - 1, Mathf.Max(start.X, end.X)), Mathf.Min(Map.GridSize.Y - 1, Mathf.Max(start.Y, end.Y)));
        _zoneRect = hi.X >= lo.X && hi.Y >= lo.Y ? new Rect2I(lo, hi - lo + Vector2I.One) : new Rect2I();
        bool removes = _zoneAnchor != null ? _zoneRemoves : Map.ZoneAt(end.X, end.Y) == _zoneKind;
        layer?.SetPreview(_zoneRect, removes);
        CanPlace = _zoneRect.Area > 0;
        BlockReason = CanPlace ? null : Lang.T("맵 밖에는 구역을 정할 수 없습니다.");
        string action = _zoneAnchor == null
            ? _zoneKind switch
            {
                ZoneKind.Clear => Lang.T("벌목 구역(그루터기까지 뽑음) · 끌어서 지정, 구역 안에서 시작하면 해제 · C: 저장 구역으로"),
                ZoneKind.Store => Lang.T("저장 구역(자원 더미를 놓음, 나무가 다시 자라지 않는 땅만) · 끌어서 지정, 구역 안에서 시작하면 해제 · C: 채집 구역으로"),
                _ => Lang.T("채집 구역(그루터기는 다시 자람) · 끌어서 지정, 구역 안에서 시작하면 해제 · C: 벌목 구역으로"),
            }
            : removes ? Lang.F("구역 해제 {0}×{1}칸 · 놓으면 적용", _zoneRect.Size.X, _zoneRect.Size.Y)
                      : Lang.F("구역 지정 {0}×{1}칸 · 놓으면 적용", _zoneRect.Size.X, _zoneRect.Size.Y);
        SetStatus(CanPlace ? Lang.F("{0} · 우클릭/Esc: 끝내기", action) : BlockReason, !CanPlace);
    }

    // 놓으면 보내고 도구는 그대로 둡니다. 다음 끌기를 바로 할 수 있습니다.
    private bool TryPlaceZone(Vector2 screenPosition)
    {
        if (_zoneAnchor == null) StartZoneStroke(screenPosition);
        UpdatePreview(screenPosition);
        bool removes = _zoneRemoves;
        Rect2I rect = _zoneRect;
        _zoneAnchor = null;
        if (!CanPlace) return false;
        Vector2I last = rect.End - Vector2I.One;
        if (!Units.RequestZone(_zoneKind, !removes, rect.Position, last)) { Cancel(); return false; }
        UpdatePreview(screenPosition);
        return true;
    }

    private Vector2I CellAt(Vector3 point) => new(
        Mathf.FloorToInt((point.X - Map.GridOrigin.X) / Map.CellSize),
        Mathf.FloorToInt((point.Z - Map.GridOrigin.Y) / Map.CellSize));

    // 구역 도구를 쥐었거나 노동자를 골랐을 때만 구역과 구역 안 나무 테두리를 진하게 보여 줍니다.
    private void UpdateZoneEmphasis()
    {
        bool emphasis = PlacingZone || (GodotObject.IsInstanceValid(Units) && Units.TryGetSelectedWorker(out _));
        if (emphasis == _zoneEmphasis || Map?.LoggingZoneLayer == null) return;
        _zoneEmphasis = emphasis;
        Map.ZoneLayer(ZoneKind.Gather)?.SetEmphasis(emphasis);
        Map.ZoneLayer(ZoneKind.Clear)?.SetEmphasis(emphasis);
        Map.ZoneLayer(ZoneKind.Store)?.SetEmphasis(emphasis);
        Map.SetZoneTreeEmphasis(emphasis);
    }

    private void EndZone()
    {
        _zoneTool = false;
        _zoneAnchor = null;
        _zoneRect = new Rect2I();
        Map?.ZoneLayer(ZoneKind.Gather)?.ClearPreview();
        Map?.ZoneLayer(ZoneKind.Clear)?.ClearPreview();
        Map?.ZoneLayer(ZoneKind.Store)?.ClearPreview();
    }

    private static ZoneKind NextZone(ZoneKind kind) => kind switch
    {
        ZoneKind.Gather => ZoneKind.Clear,
        ZoneKind.Clear => ZoneKind.Store,
        _ => ZoneKind.Gather,
    };
}
