using Godot;
using System.Collections.Generic;
using System.Globalization;

// 경기 중에 바뀌는 바닥 표시: 노동자가 다듬은 땅(BuiltRoads), 우리 팀 채집·저장 구역(LoggingZones 두 장)과
// 채집 구역에 걸친 나무의 테두리, 저장 구역의 자원 더미(ResourcePiles).
// 모두 서버 메시지를 그대로 그리며 판정은 서버가 합니다.
public partial class MapWorld
{
    private BuiltRoads _builtRoads;
    private LoggingZones _loggingZones, _storageZones;
    private ResourcePiles _piles;
    private ZoneKind[] _zone;

    // 저장 구역은 더미가 놓이는 바닥이라 눈에 덜 띄게, 잿빛이 도는 청회색으로 칠합니다.
    private static readonly Color StorageZoneColor = new(0.56f, 0.64f, 0.68f);
    // 채집 구역 색(LoggingZone.gdshader의 zone_color 기본값과 같은 황동)
    private static readonly Color GatheringZoneColor = new(0.85f, 0.68f, 0.27f);
    // 구역 안 나무 테두리 두께(화면 픽셀). 구역 도구를 쥐었거나 노동자를 골랐을 때는 더 굵게 그립니다.
    private const float ZoneTreeOutline = 1.6f, ZoneTreeOutlineEmphasized = 2.8f;
    private static ShaderMaterial _gatherTreeOutline;
    public static ShaderMaterial GatherTreeOutline => _gatherTreeOutline ??= TreeOutline(GatheringZoneColor);
    // 구역 종류의 바닥 색(구역 막대 버튼 그림도 같은 색)
    public static Color ZoneColor(ZoneKind kind) => kind switch
    {
        ZoneKind.Store => StorageZoneColor,
        _ => GatheringZoneColor,
    };

    public LoggingZones LoggingZoneLayer => _loggingZones;
    public ResourcePiles Piles => _piles;
    public LoggingZones ZoneLayer(ZoneKind kind) => kind switch
    {
        ZoneKind.Gather => _loggingZones,
        ZoneKind.Store => _storageZones,
        _ => null,
    };
    public event System.Action LoggingZoneChanged;

    private void CreateOverlays(Node3D terrain)
    {
        _builtRoads = new BuiltRoads { Name = "BuiltRoads" };
        _loggingZones = new LoggingZones { Name = "LoggingZones" };
        _storageZones = new LoggingZones { Name = "StorageZones", Lift = 0.016f };
        _piles = new ResourcePiles { Name = "ResourcePiles" };
        AddChild(_builtRoads);
        AddChild(_loggingZones);
        AddChild(_storageZones);
        AddChild(_piles);
        _builtRoads.Configure(GridOrigin, CellSize, GridSize);
        _loggingZones.Configure(GridOrigin, CellSize, GridSize);
        _storageZones.Configure(GridOrigin, CellSize, GridSize);
        _storageZones.SetZoneColor(StorageZoneColor);
        _piles.Configure(GridOrigin, CellSize, GridSize);
        _zone = new ZoneKind[GridSize.X * GridSize.Y];
    }

    // ── 채집·저장 구역 ──

    public ZoneKind ZoneAt(int x, int z) =>
        _zone != null && x >= 0 && z >= 0 && x < GridSize.X && z < GridSize.Y ? _zone[z * GridSize.X + x] : ZoneKind.None;

    // 나무를 캐는 채집 구역인지
    public bool IsLoggingZone(int x, int z) => ZoneAt(x, z) == ZoneKind.Gather;

    // 나무가 차지한 칸 중 하나라도 우리 채집 구역이면 벨 수 있습니다(서버와 같은 기준).
    public bool TreeInLoggingZone(uint treeId)
    {
        if (!TryTreeCell(treeId, out int x, out int z)) return false;
        for (int dz = 0; dz < _map.TreeSize; dz++)
            for (int dx = 0; dx < _map.TreeSize; dx++)
                if (IsLoggingZone(x + dx, z + dz)) return true;
        return false;
    }

    // LOG_ZONE_ROW(채집)·STORE_ZONE_ROW(저장) z [x 칸수 …]: 그 줄에서 그 종류 구역 전부.
    // 묶음이 없으면 그 줄에 그 구역이 없습니다.
    public bool ApplyZoneRow(string[] parts, ZoneKind kind)
    {
        string name = kind == ZoneKind.Store ? "STORE_ZONE_ROW" : "LOG_ZONE_ROW";
        if (!_accepted || kind == ZoneKind.None || parts.Length < 2 || parts.Length % 2 != 0 || !Cell(parts[1], out int z) || z >= GridSize.Y)
            return Fail(Lang.F("잘못된 {0} 메시지", name));
        var row = new bool[GridSize.X];
        for (int i = 2; i < parts.Length; i += 2)
        {
            if (!Cell(parts[i], out int x) || !Cell(parts[i + 1], out int count) || count < 1 || x + count > GridSize.X)
                return Fail(Lang.F("잘못된 {0} 메시지", name));
            for (int dx = 0; dx < count; dx++) row[x + dx] = true;
        }
        LoggingZones layer = ZoneLayer(kind);
        for (int x = 0; x < GridSize.X; x++)
        {
            int i = z * GridSize.X + x;
            if (row[x])
            {
                if (_zone[i] != kind && _zone[i] != ZoneKind.None) ZoneLayer(_zone[i])?.SetZone(new Vector2I(x, z), false);
                _zone[i] = kind;
            }
            else if (_zone[i] == kind) _zone[i] = ZoneKind.None;
            layer?.SetZone(new Vector2I(x, z), row[x]);
        }
        RefreshTreeOutlinesOnRow(z);
        LoggingZoneChanged?.Invoke();
        return true;
    }

    private void ResetLoggingZone()
    {
        if (_zone == null) return;
        System.Array.Clear(_zone);
        _loggingZones?.Clear();
        _storageZones?.Clear();
        _piles?.Clear();
        for (int z = 0; z < GridSize.Y; z++) RefreshTreeOutlinesOnRow(z);
        LoggingZoneChanged?.Invoke();
    }

    // ── 구역 안 나무 테두리 ──
    // 바닥 빗금은 나무 수관에 가려 위에서 잘 안 보이므로, 우리 채집 구역에 걸친 나무에는 채집 구역 색(황동) 테두리를 씌웁니다.

    private static ShaderMaterial TreeOutline(Color color)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://visuals/ModelOutline.gdshader") };
        material.SetShaderParameter("outline_color", color);
        material.SetShaderParameter("width_pixels", ZoneTreeOutline);
        return material;
    }

    public void SetZoneTreeEmphasis(bool emphasized)
    {
        float width = emphasized ? ZoneTreeOutlineEmphasized : ZoneTreeOutline;
        GatherTreeOutline.SetShaderParameter("width_pixels", width);
    }

    // 그 나무(맵의 T 칸 x, z)가 채집 구역에 걸쳤으면 Gather, 아니면 None
    public ZoneKind TreeZone(int x, int z)
    {
        if (_map == null) return ZoneKind.None;
        for (int dz = 0; dz < _map.TreeSize; dz++)
            for (int dx = 0; dx < _map.TreeSize; dx++)
                if (ZoneAt(x + dx, z + dz) == ZoneKind.Gather) return ZoneKind.Gather;
        return ZoneKind.None;
    }

    private void RefreshTreeOutline(int x, int z)
    {
        if (Resources == null || !Resources.TryGetResource(TreeId(x, z), out ResourceNode tree)) return;
        tree.SetZoneOutline(TreeZone(x, z) == ZoneKind.Gather ? GatherTreeOutline : null);
    }

    // z 줄의 칸을 덮는 나무만 다시 봅니다. 나무는 T 칸에서 TreeSize×TreeSize 칸을 덮습니다.
    private void RefreshTreeOutlinesOnRow(int z)
    {
        if (_map == null) return;
        for (int tz = Mathf.Max(0, z - _map.TreeSize + 1); tz <= z && tz < _map.Rows.Length; tz++)
            for (int x = 0; x < _map.Rows[tz].Length; x++)
                if (_map.Rows[tz][x] == 'T') RefreshTreeOutline(x, tz);
    }

    // ── 자원 더미 ──

    // 그 칸에 우리 팀 더미가 놓였는지. 더미 칸에는 건물을 지을 수 없습니다(서버와 같은 기준).
    public bool HasPile(int x, int z) => _piles != null && _piles.Covers(new Vector2I(x, z));

    // PILE id 팀 종류 cx cz 칸수 양 흘림: 더미 하나가 (cx, cz)부터 칸수×칸수 칸을 덮습니다. 양 0이면 없어졌습니다.
    // 적 더미는 시야 안에 있을 때만 옵니다.
    public bool ApplyPile(string[] parts)
    {
        if (!_accepted || parts.Length != 9 ||
            !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint id) || id == 0 ||
            !uint.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out uint type) ||
            !Cell(parts[4], out int x) || !Cell(parts[5], out int z) || !Cell(parts[6], out int side) || side < 1 ||
            x + side > GridSize.X || z + side > GridSize.Y ||
            !Cell(parts[7], out int amount) || (parts[8] != "0" && parts[8] != "1"))
            return Fail(Lang.T("잘못된 PILE 메시지"));
        if (!uint.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out uint team))
            return Fail(Lang.T("잘못된 PILE 메시지"));
        if (amount == 0) _piles?.Remove(id); // 없어졌거나 시야에서 벗어난 적 더미
        else _piles?.Set(id, type, new Rect2I(x, z, side, side), amount, parts[8] == "1", team);
        return true;
    }

    // 그 지점을 덮는 적 더미 ID. 없으면 0 (오른쪽 클릭 공격)
    public uint EnemyPileAt(Vector3 point, uint localTeam)
    {
        if (_piles == null || !point.IsFinite() || CellSize <= 0) return 0;
        var cell = new Vector2I(Mathf.FloorToInt((point.X - GridOrigin.X) / CellSize), Mathf.FloorToInt((point.Z - GridOrigin.Y) / CellSize));
        return _piles.EnemyAt(cell, localTeam);
    }

    // 나무 ID → 맵의 T 칸. 맵에 없는 나무면 false
    private bool TryTreeCell(uint id, out int x, out int z)
    {
        x = z = 0;
        if (_map == null || id == 0 || id > (long)_map.Rows.Length * _map.Rows[0].Length) return false;
        int index = (int)id - 1;
        x = index % _map.Rows[0].Length;
        z = index / _map.Rows[0].Length;
        return _map.Rows[z][x] == 'T';
    }

    private static bool Cell(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
