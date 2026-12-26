using Godot;

// 구역 도구: 생산 패널 구역 쪽의 Q 저장 · W 채집 · E 구역 지우기 중 하나를 집은 뒤
// 땅을 눌러 끌고 놓으면 그 칸 사각형을 STORE_ZONE(저장)·LOG_ZONE(채집)으로 보냅니다.
// 저장·채집 도구는 늘 더합니다(다른 종류 칸은 덮어씁니다). 기존 구역 위에서 시작해도 빼지 않습니다.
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
    private Control _zoneFrame;
    private Vector2I _lastZoneSize;
    private Vector2 _zonePointer;
    private static readonly ZoneKind[] ZoneKinds = { ZoneKind.Gather, ZoneKind.Store };
    // 쥔 도구가 무엇인지 커서 오른쪽 아래에 작은 아이콘으로 보여 줍니다(생산 패널 버튼과 같은 그림).
    private const float CursorIconSize = 26;
    private static readonly Vector2 CursorIconOffset = new(14, 20);

    // 커서 아이콘 이름: 생산 패널 구역 쪽 버튼과 같은 ui/icons 그림입니다.
    public static string ZoneIconName(ZoneKind kind) => kind switch
    {
        ZoneKind.Store => "zone-store",
        ZoneKind.Gather => "zone-gather",
        _ => "zone-erase",
    };

    // 지금 커서 옆에 보이는 구역 아이콘 이름. 보이지 않으면 null
    public string ZoneCursorIcon => PlacingZone && _zoneFrame is { Visible: true } && _zoneCursorShown ? ZoneIconName(_zoneKind) : null;
    private bool _zoneCursorShown;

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
        _crew = _tunnel = 0;
        UpdatePreview(GetViewport().GetMousePosition());
        ZoneToolChanged?.Invoke();
        return true;
    }

    // 왼쪽 버튼을 누른 칸이 사각형의 한 모서리입니다. 구역을 빼는 것은 구역 지우기 도구뿐입니다.
    public void StartZoneStroke(Vector2 screenPosition)
    {
        if (!PlacingZone || !GroundPoint(screenPosition, out Vector3 point)) return;
        Vector2I cell = CellAt(point);
        _zoneAnchor = cell;
        _lastZoneSize = Vector2I.One;
        _zoneRemoves = _zoneKind == EraseZones;
        UpdatePreview(screenPosition);
    }

    // 지우기는 채집 구역 장(맨 아래)에 붉은 엇빗금으로 미리 보여 줍니다.
    private LoggingZones PreviewLayer => Map.ZoneLayer(_zoneKind == EraseZones ? ZoneKind.Gather : _zoneKind);

    private void UpdateZonePreview(Vector2 screenPosition, bool releasing = false)
    {
        _preview.Hide();
        LoggingZones layer = PreviewLayer;
        if (!GroundPoint(screenPosition, out Vector3 point))
        {
            _zoneFrame.Hide();
            _zoneCursorShown = false;
            layer?.ClearPreview();
            BlockReason = Lang.T("전장에서 구역을 그을 곳을 선택하세요.");
            Status?.Hide();
            return;
        }
        Vector2I end = CellAt(point);
        Vector2I start = _zoneAnchor ?? end;
        Vector2I lo = new(Mathf.Max(0, Mathf.Min(start.X, end.X)), Mathf.Max(0, Mathf.Min(start.Y, end.Y)));
        Vector2I hi = new(Mathf.Min(Map.GridSize.X - 1, Mathf.Max(start.X, end.X)), Mathf.Min(Map.GridSize.Y - 1, Mathf.Max(start.Y, end.Y)));
        _zoneRect = hi.X >= lo.X && hi.Y >= lo.Y ? new Rect2I(lo, hi - lo + Vector2I.One) : new Rect2I();
        bool removes = _zoneKind == EraseZones;
        layer?.SetPreview(_zoneRect, removes);
        CanPlace = _zoneRect.Area > 0;
        // 도구를 쥔 동안 커서 아이콘이 따라다니고, 끄는 중이면 테두리와 크기도 그립니다.
        _zoneCursorShown = true;
        _zoneFrame.Visible = true;
        _zonePointer = screenPosition;
        _zoneFrame.QueueRedraw();
        if (CanPlace && _zoneAnchor.HasValue)
        {
            if (_lastZoneSize != _zoneRect.Size && !releasing)
                Sfx.Interface("zone-tick");
            _lastZoneSize = _zoneRect.Size;
        }
        BlockReason = CanPlace ? null : Lang.T("맵 밖에는 구역을 정할 수 없습니다.");
        SetStatus(CanPlace ? "" : BlockReason, !CanPlace);
    }

    // Screen-space perimeter stays readable through tree crowns and at maximum zoom.
    private void DrawZoneFrame()
    {
        if (!_zoneTool) return;
        DrawZoneCursorIcon();
        if (!_zoneAnchor.HasValue || !CanPlace) return;
        Vector2 Project(int x, int z) => Camera.UnprojectPosition(
            new Vector3(Map.GridOrigin.X + x * Map.CellSize, 0, Map.GridOrigin.Y + z * Map.CellSize));
        Vector2I a = _zoneRect.Position, b = _zoneRect.End;
        Vector2[] corners = { Project(a.X, a.Y), Project(b.X, a.Y), Project(b.X, b.Y), Project(a.X, b.Y), Project(a.X, a.Y) };
        Color ink = new("151917");
        Color accent = _zoneRemoves ? new("ff796c") : _zoneKind == ZoneKind.Store ? new("78e4ff") : new("ffda72");
        _zoneFrame.DrawPolyline(corners, ink, 4, true);
        _zoneFrame.DrawPolyline(corners, accent, 2, true);

        string label = $"{_zoneRect.Size.X}×{_zoneRect.Size.Y}";
        Font font = _zoneFrame.GetThemeDefaultFont();
        Vector2 size = font.GetStringSize(label, fontSize: 14).Ceil() + new Vector2(18, 6);
        Vector2 at = _zonePointer + new Vector2(16, -size.Y - 9);
        if (at.X + size.X > _zoneFrame.Size.X) at.X = _zonePointer.X - size.X - 16;
        if (at.Y < 0) at.Y = _zonePointer.Y + 20;
        Rect2 box = new(at.Floor(), size);
        _zoneFrame.DrawRect(box, ink);
        _zoneFrame.DrawRect(box, accent, false, 1);
        _zoneFrame.DrawString(font, box.Position + new Vector2(9, 3 + font.GetAscent(14)), label,
            fontSize: 14, modulate: accent);
    }

    private void DrawZoneCursorIcon()
    {
        if (!_zoneCursorShown) return;
        Texture2D icon = GD.Load<Texture2D>($"res://ui/icons/{ZoneIconName(_zoneKind)}.svg");
        if (icon == null) return;
        Vector2 at = _zonePointer + CursorIconOffset;
        if (at.X + CursorIconSize > _zoneFrame.Size.X) at.X = _zonePointer.X - CursorIconOffset.X - CursorIconSize;
        if (at.Y + CursorIconSize > _zoneFrame.Size.Y) at.Y = _zonePointer.Y - CursorIconOffset.Y - CursorIconSize;
        Rect2 box = new(at.Floor(), new Vector2(CursorIconSize, CursorIconSize));
        _zoneFrame.DrawRect(box.Grow(2), new Color("151917"));
        _zoneFrame.DrawTextureRect(icon, box, false);
    }

    // 놓으면 보내고 도구는 그대로 둡니다. 다음 끌기를 바로 할 수 있습니다.
    private bool TryPlaceZone(Vector2 screenPosition)
    {
        if (_zoneAnchor == null) StartZoneStroke(screenPosition);
        CanPlace = false;
        UpdateZonePreview(screenPosition, releasing: true);
        bool removes = _zoneRemoves;
        Rect2I rect = _zoneRect;
        _zoneAnchor = null;
        if (!CanPlace) return false;
        Vector2I last = rect.End - Vector2I.One;
        bool sent = false;
        foreach (ZoneKind kind in ZoneKinds)
        {
            if (_zoneKind == EraseZones ? !HasZone(rect, kind) : kind != _zoneKind) continue;
            if (!Units.RequestZone(kind, !removes, rect.Position, last)) { Cancel(); return false; }
            sent = true;
        }
        // A mixed erase sends two commands, but the player made only one stroke.
        if (sent) Sfx.Interface(removes ? "zone-erase" : _zoneKind == ZoneKind.Store ? "zone-store" : "zone-gather");
        UpdatePreview(screenPosition);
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

    // 구역 도구를 쥐었거나 크루를 골랐을 때만 구역과 구역 안 나무 테두리를 진하게 보여 줍니다.
    private void UpdateZoneEmphasis()
    {
        bool emphasis = PlacingZone || (GodotObject.IsInstanceValid(Units) && Units.TryGetSelectedCrew(out _));
        if (emphasis == _zoneEmphasis || Map?.LoggingZoneLayer == null) return;
        _zoneEmphasis = emphasis;
        foreach (ZoneKind kind in ZoneKinds) Map.ZoneLayer(kind)?.SetEmphasis(emphasis);
        Map.SetZoneTreeEmphasis(emphasis);
    }

    private void EndZone()
    {
        bool held = _zoneTool;
        _zoneTool = false;
        _zoneFrame?.Hide();
        _zoneCursorShown = false;
        _zoneAnchor = null;
        _zoneRect = new Rect2I();
        foreach (ZoneKind kind in ZoneKinds) Map?.ZoneLayer(kind)?.ClearPreview();
        if (held) ZoneToolChanged?.Invoke();
    }
}
