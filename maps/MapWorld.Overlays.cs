using Godot;
using System.Collections.Generic;
using System.Globalization;

// 경기 중에 바뀌는 바닥 표시: 노동자가 깐 길(BuiltRoads), 우리 팀 벌목 구역(LoggingZones),
// 다 벤 나무의 그루터기(FelledTree). 모두 서버 메시지를 그대로 그리며 판정은 서버가 합니다.
public partial class MapWorld
{
    private static readonly PackedScene FelledTreeScene = GD.Load<PackedScene>("res://resources/trees/FelledTree.tscn");

    private BuiltRoads _builtRoads;
    private LoggingZones _loggingZones;
    private Node3D _stumpRoot;
    private bool[] _zone;
    private readonly Dictionary<uint, Node3D> _stumps = new();

    public LoggingZones LoggingZoneLayer => _loggingZones;
    public event System.Action LoggingZoneChanged;

    private void CreateOverlays(Node3D terrain)
    {
        _builtRoads = new BuiltRoads { Name = "BuiltRoads" };
        _loggingZones = new LoggingZones { Name = "LoggingZones" };
        _stumpRoot = new Node3D { Name = "Stumps" };
        AddChild(_builtRoads);
        AddChild(_loggingZones);
        AddChild(_stumpRoot);
        _builtRoads.Configure(GridOrigin, CellSize, GridSize);
        _loggingZones.Configure(GridOrigin, CellSize, GridSize);
        _zone = new bool[GridSize.X * GridSize.Y];
        _stumps.Clear();
    }

    // ── 벌목 구역 ──

    public bool IsLoggingZone(int x, int z) =>
        _zone != null && x >= 0 && z >= 0 && x < GridSize.X && z < GridSize.Y && _zone[z * GridSize.X + x];

    // 나무가 차지한 칸 중 하나라도 우리 구역이면 벨 수 있습니다(서버와 같은 기준).
    public bool TreeInLoggingZone(uint treeId)
    {
        if (!TryTreeCell(treeId, out int x, out int z)) return false;
        for (int dz = 0; dz < _map.TreeSize; dz++)
            for (int dx = 0; dx < _map.TreeSize; dx++)
                if (IsLoggingZone(x + dx, z + dz)) return true;
        return false;
    }

    // LOG_ZONE_ROW z [x 칸수 …]: 그 줄의 우리 구역 전부. 묶음이 없으면 그 줄에 구역이 없습니다.
    public bool ApplyLoggingZoneRow(string[] parts)
    {
        if (!_accepted || parts.Length < 2 || parts.Length % 2 != 0 || !Cell(parts[1], out int z) || z >= GridSize.Y)
            return Fail(Lang.T("잘못된 LOG_ZONE_ROW 메시지"));
        var row = new bool[GridSize.X];
        for (int i = 2; i < parts.Length; i += 2)
        {
            if (!Cell(parts[i], out int x) || !Cell(parts[i + 1], out int count) || count < 1 || x + count > GridSize.X)
                return Fail(Lang.T("잘못된 LOG_ZONE_ROW 메시지"));
            for (int dx = 0; dx < count; dx++) row[x + dx] = true;
        }
        for (int x = 0; x < GridSize.X; x++)
        {
            _zone[z * GridSize.X + x] = row[x];
            _loggingZones?.SetZone(new Vector2I(x, z), row[x]);
        }
        LoggingZoneChanged?.Invoke();
        return true;
    }

    private void ResetLoggingZone()
    {
        if (_zone == null) return;
        System.Array.Clear(_zone);
        _loggingZones?.Clear();
        LoggingZoneChanged?.Invoke();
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
