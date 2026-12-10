using Godot;
using System.Collections.Generic;
using System.Globalization;

// 경기 중에 바뀌는 바닥 표시: 노동자가 다듬은 땅(BuiltRoads), 우리 팀 채집·벌목·저장 구역(LoggingZones 세 장)과
// 그 구역에 걸친 나무의 테두리, 다 벤 나무의 그루터기(FelledTree), 저장 구역의 자원 더미(ResourcePiles).
// 모두 서버 메시지를 그대로 그리며 판정은 서버가 합니다.
public partial class MapWorld
{
    private static readonly PackedScene FelledTreeScene = GD.Load<PackedScene>("res://resources/trees/FelledTree.tscn");

    private BuiltRoads _builtRoads;
    private LoggingZones _loggingZones, _clearingZones, _storageZones;
    private ResourcePiles _piles;
    private Node3D _stumpRoot;
    private ZoneKind[] _zone;
    private readonly Dictionary<uint, Node3D> _stumps = new();

    // 벌목 구역은 채집 구역(황동)과 헷갈리지 않게 녹슨 적갈색으로 칠합니다.
    private static readonly Color ClearingZoneColor = new(0.78f, 0.42f, 0.28f);
    // 저장 구역은 더미가 놓이는 바닥이라 눈에 덜 띄게, 잿빛이 도는 청회색으로 칠합니다.
    private static readonly Color StorageZoneColor = new(0.56f, 0.64f, 0.68f);
    // 채집 구역 색(LoggingZone.gdshader의 zone_color 기본값과 같은 황동)
    private static readonly Color GatheringZoneColor = new(0.85f, 0.68f, 0.27f);
    // 구역 안 나무 테두리 두께(화면 픽셀). 구역 도구를 쥐었거나 노동자를 골랐을 때는 더 굵게 그립니다.
    private const float ZoneTreeOutline = 1.6f, ZoneTreeOutlineEmphasized = 2.8f;
    private static ShaderMaterial _gatherTreeOutline, _clearTreeOutline;
    public static ShaderMaterial GatherTreeOutline => _gatherTreeOutline ??= TreeOutline(GatheringZoneColor);
    public static ShaderMaterial ClearTreeOutline => _clearTreeOutline ??= TreeOutline(ClearingZoneColor);
    // 구역 종류의 바닥 색(구역 막대 버튼 그림도 같은 색)
    public static Color ZoneColor(ZoneKind kind) => kind switch
    {
        ZoneKind.Clear => ClearingZoneColor,
        ZoneKind.Store => StorageZoneColor,
        _ => GatheringZoneColor,
    };

    public LoggingZones LoggingZoneLayer => _loggingZones;
    public ResourcePiles Piles => _piles;
    public LoggingZones ZoneLayer(ZoneKind kind) => kind switch
    {
        ZoneKind.Gather => _loggingZones,
        ZoneKind.Clear => _clearingZones,
        ZoneKind.Store => _storageZones,
        _ => null,
    };
    public event System.Action LoggingZoneChanged;

    private void CreateOverlays(Node3D terrain)
    {
        _builtRoads = new BuiltRoads { Name = "BuiltRoads" };
        _loggingZones = new LoggingZones { Name = "LoggingZones" };
        _clearingZones = new LoggingZones { Name = "ClearingZones", Lift = 0.014f };
        _storageZones = new LoggingZones { Name = "StorageZones", Lift = 0.016f };
        _stumpRoot = new Node3D { Name = "Stumps" };
        _piles = new ResourcePiles { Name = "ResourcePiles" };
        AddChild(_builtRoads);
        AddChild(_loggingZones);
        AddChild(_clearingZones);
        AddChild(_storageZones);
        AddChild(_stumpRoot);
        AddChild(_piles);
        _builtRoads.Configure(GridOrigin, CellSize, GridSize);
        _loggingZones.Configure(GridOrigin, CellSize, GridSize);
        _clearingZones.Configure(GridOrigin, CellSize, GridSize);
        _clearingZones.SetZoneColor(ClearingZoneColor);
        _storageZones.Configure(GridOrigin, CellSize, GridSize);
        _storageZones.SetZoneColor(StorageZoneColor);
        _piles.Configure(GridOrigin, CellSize, GridSize);
        _zone = new ZoneKind[GridSize.X * GridSize.Y];
        _stumps.Clear();
    }

    // ── 채집·벌목·저장 구역 ──

    public ZoneKind ZoneAt(int x, int z) =>
        _zone != null && x >= 0 && z >= 0 && x < GridSize.X && z < GridSize.Y ? _zone[z * GridSize.X + x] : ZoneKind.None;

    // 나무를 베는 구역(채집·벌목)인지
    public bool IsLoggingZone(int x, int z) => ZoneAt(x, z) is ZoneKind.Gather or ZoneKind.Clear;

    // 나무가 차지한 칸 중 하나라도 우리 채집·벌목 구역이면 벨 수 있습니다(서버와 같은 기준).
    public bool TreeInLoggingZone(uint treeId)
    {
        if (!TryTreeCell(treeId, out int x, out int z)) return false;
        for (int dz = 0; dz < _map.TreeSize; dz++)
            for (int dx = 0; dx < _map.TreeSize; dx++)
                if (IsLoggingZone(x + dx, z + dz)) return true;
        return false;
    }

    // LOG_ZONE_ROW(채집)·CLEAR_ZONE_ROW(벌목)·STORE_ZONE_ROW(저장) z [x 칸수 …]: 그 줄에서 그 종류 구역 전부.
    // 묶음이 없으면 그 줄에 그 구역이 없습니다.
    public bool ApplyZoneRow(string[] parts, ZoneKind kind)
    {
        string name = kind switch { ZoneKind.Clear => "CLEAR_ZONE_ROW", ZoneKind.Store => "STORE_ZONE_ROW", _ => "LOG_ZONE_ROW" };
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
        _clearingZones?.Clear();
        _storageZones?.Clear();
        _piles?.Clear();
        for (int z = 0; z < GridSize.Y; z++) RefreshTreeOutlinesOnRow(z);
        LoggingZoneChanged?.Invoke();
    }

    // ── 구역 안 나무 테두리 ──
    // 바닥 빗금은 나무 수관에 가려 위에서 잘 안 보이므로, 우리 채집·벌목 구역에 걸친 나무에는 그 구역 색(채집 황동,
    // 벌목 녹슨 적갈색) 테두리를 씌웁니다. 두 구역에 함께 걸치면 그루터기까지 뽑는 벌목 색이 앞섭니다(서버 stump_pull.go와 같은 기준).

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
        ClearTreeOutline.SetShaderParameter("width_pixels", width);
    }

    // 그 나무(맵의 T 칸 x, z)가 걸친 구역 중 테두리 색을 정하는 종류: 벌목 > 채집 > 없음
    public ZoneKind TreeZone(int x, int z)
    {
        if (_map == null) return ZoneKind.None;
        ZoneKind kind = ZoneKind.None;
        for (int dz = 0; dz < _map.TreeSize; dz++)
            for (int dx = 0; dx < _map.TreeSize; dx++)
            {
                ZoneKind here = ZoneAt(x + dx, z + dz);
                if (here == ZoneKind.Clear) return ZoneKind.Clear;
                if (here == ZoneKind.Gather) kind = ZoneKind.Gather;
            }
        return kind;
    }

    private void RefreshTreeOutline(int x, int z)
    {
        if (Resources == null || !Resources.TryGetResource(TreeId(x, z), out ResourceNode tree)) return;
        tree.SetZoneOutline(TreeZone(x, z) switch
        {
            ZoneKind.Clear => ClearTreeOutline,
            ZoneKind.Gather => GatherTreeOutline,
            _ => null,
        });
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

    // ── 그루터기 ──

    public bool HasStump(uint treeId) => _stumps.ContainsKey(treeId);
    public int StumpCount => _stumps.Count;

    // STUMP 나무ID 남은초 재생초: 그루터기가 있고 남은초 뒤 다시 자랍니다. -1이면 그루터기가 없어졌습니다.
    public bool ApplyStump(string[] parts)
    {
        if (!_accepted || parts.Length != 4 || !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint id) ||
            !int.TryParse(parts[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int left) || left < -1 ||
            !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int total) || total < 1 ||
            !TryTreeCell(id, out int x, out int z))
            return Fail(Lang.T("잘못된 STUMP 메시지"));
        if (left < 0) RemoveStump(id);
        else if (!_stumps.ContainsKey(id)) AddStump(id, x, z);
        return true;
    }

    private void AddStump(uint id, int x, int z)
    {
        if (_stumpRoot == null) return;
        var holder = new Node3D { Name = $"Stump_{id}", Position = TreeCenter(x, z) };
        var visual = new Node3D { Name = "Visual" };
        ResourceManager.ApplyVariation(visual, id);
        holder.AddChild(visual);
        Node3D stump = FelledTreeScene.Instantiate<Node3D>();
        stump.Set("species", (int)TreeVariant(x, z));
        visual.AddChild(stump);
        _stumpRoot.AddChild(holder);
        _stumps[id] = holder;
    }

    private void RemoveStump(uint id)
    {
        if (!_stumps.Remove(id, out Node3D holder)) return;
        holder.GetParent()?.RemoveChild(holder);
        holder.QueueFree();
    }

    private void ClearStumps()
    {
        foreach (uint id in new List<uint>(_stumps.Keys)) RemoveStump(id);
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
