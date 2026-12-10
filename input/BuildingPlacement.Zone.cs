using Godot;

// 구역 도구: 미니맵 위 구역 막대(ZoneBar)의 F1 저장 · F2 채집 · F3 벌목 · F4 구역 지우기 중 하나를 집은 뒤
// 땅을 눌러 끌고 놓으면 그 칸 사각형을 STORE_ZONE(저장)·LOG_ZONE(채집)·CLEAR_ZONE(벌목)으로 보냅니다.
// 같은 종류의 구역 칸에서 끌기 시작하면 빼고, 아니면 더합니다(다른 종류 칸은 덮어씁니다).
// 구역 지우기는 사각형 안의 모든 종류 구역을 뺍니다(있는 종류마다 해제 명령 하나). 도구는 우클릭·Esc나
// 같은 키를 다시 누를 때까지 계속 쥐고 있습니다. 구역은 서버가 정합니다.
public partial class BuildingPlacement
{
    // 구역 지우기 도구는 종류 없음(None)으로 나타냅니다.
    public const ZoneKind EraseZones = ZoneKind.None;
    public bool PlacingZone => Active && _zoneTool;
    public bool ZoneStrokeRemoves => _zoneRemoves;
    // 쥔 구역 도구의 종류. 구역 지우기면 EraseZones
    public ZoneKind ZoneTool => _zoneKind;
    public event System.Action ZoneToolChanged;
    private bool _zoneTool, _zoneRemoves, _zoneEmphasis;
    private ZoneKind _zoneKind = ZoneKind.Gather;
    private Vector2I? _zoneAnchor;
    private Rect2I _zoneRect;
    private static readonly ZoneKind[] ZoneKinds = { ZoneKind.Gather, ZoneKind.Clear, ZoneKind.Store };

    // 그 종류의 구역 도구(EraseZones면 구역 지우기)를 집습니다. 같은 키로 내려놓는 것은 Main이 정합니다.
    public bool BeginZone(ZoneKind kind)
    {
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
        ZoneToolChanged?.Invoke();
        return true;
    }

    // 왼쪽 버튼을 누른 칸이 사각형의 한 모서리입니다. 그 칸이 같은 종류 구역이면 이번 끌기는 해제입니다.
    public void StartZoneStroke(Vector2 screenPosition)
    {
        if (!PlacingZone || !GroundPoint(screenPosition, out Vector3 point)) return;
        Vector2I cell = CellAt(point);
        _zoneAnchor = cell;
        _zoneRemoves = _zoneKind == EraseZones || Map.ZoneAt(cell.X, cell.Y) == _zoneKind;
        UpdatePreview(screenPosition);
    }

    // 지우기는 채집 구역 장(맨 아래)에 붉은 엇빗금으로 미리 보여 줍니다.
    private LoggingZones PreviewLayer => Map.ZoneLayer(_zoneKind == EraseZones ? ZoneKind.Gather : _zoneKind);

    private void UpdateZonePreview(Vector2 screenPosition)
    {
        _preview.Hide();
        LoggingZones layer = PreviewLayer;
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
        bool removes = _zoneAnchor != null ? _zoneRemoves : _zoneKind == EraseZones || Map.ZoneAt(end.X, end.Y) == _zoneKind;
        layer?.SetPreview(_zoneRect, removes);
        CanPlace = _zoneRect.Area > 0;
        BlockReason = CanPlace ? null : Lang.T("맵 밖에는 구역을 정할 수 없습니다.");
        string action = _zoneAnchor == null
            ? _zoneKind switch
            {
                ZoneKind.Clear => Lang.T("벌목 구역(그루터기까지 뽑음) · 끌어서 지정, 구역 안에서 시작하면 해제"),
                ZoneKind.Store => Lang.T("저장 구역(자원 더미를 놓음, 어디든 · 그 위 그루터기는 다시 자라지 않음) · 끌어서 지정, 구역 안에서 시작하면 해제"),
                EraseZones => Lang.T("구역 지우기 · 끌어서 그 안의 저장·채집·벌목 구역을 모두 해제"),
                _ => Lang.T("채집 구역(그루터기는 다시 자람) · 끌어서 지정, 구역 안에서 시작하면 해제"),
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
        bool sent = _zoneKind == EraseZones ? EraseZonesIn(rect) : Units.RequestZone(_zoneKind, !removes, rect.Position, last);
        if (!sent) { Cancel(); return false; }
        UpdatePreview(screenPosition);
        return true;
    }

    // 사각형 안에 있는 종류만 해제 명령을 보냅니다. 지울 구역이 없으면 보내지 않고 도구도 그대로 둡니다.
    private bool EraseZonesIn(Rect2I rect)
    {
        Vector2I last = rect.End - Vector2I.One;
        foreach (ZoneKind kind in ZoneKinds)
            if (HasZone(rect, kind) && !Units.RequestZone(kind, false, rect.Position, last)) return false;
        return true;
    }

    private bool HasZone(Rect2I rect, ZoneKind kind)
    {
        for (int z = rect.Position.Y; z < rect.End.Y; z++)
            for (int x = rect.Position.X; x < rect.End.X; x++)
                if (Map.ZoneAt(x, z) == kind) return true;
        return false;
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
        foreach (ZoneKind kind in ZoneKinds) Map.ZoneLayer(kind)?.SetEmphasis(emphasis);
        Map.SetZoneTreeEmphasis(emphasis);
    }

    private void EndZone()
    {
        bool held = _zoneTool;
        _zoneTool = false;
        _zoneAnchor = null;
        _zoneRect = new Rect2I();
        foreach (ZoneKind kind in ZoneKinds) Map?.ZoneLayer(kind)?.ClearPreview();
        if (held) ZoneToolChanged?.Invoke();
    }
}
