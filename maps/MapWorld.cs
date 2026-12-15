using Godot;
using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Linq;
using System.Globalization;

// 맵의 기본 상태를 로컬에서 생성하고 서버 변경분을 적용합니다.
public partial class MapWorld : Node3D
{
    [Export(PropertyHint.File, "*.json")] public string MapPath = "res://maps/test.json";
    [Export] public ResourceManager Resources;
    public string MapHash { get; private set; }
    public bool HasMap => _map != null;
    public string[] LaneNames => _map?.Lanes?.Select(lane => lane?.Name ?? "").ToArray() ?? Array.Empty<string>();
    public bool IsSynchronized { get; private set; }
    public string SyncError { get; private set; }
    private MapFile _map;
    private bool _accepted;
    private bool[] _visionBlocked;
    private Image _felled;
    private ImageTexture _felledTexture;
    private bool _felledPending;
    private bool[] _paved; // Cells workers trimmed (ROAD); still buildable.
    public uint OcclusionVersion { get; private set; }
    public Vector2 GridOrigin => new(_map.OriginX, _map.OriginZ);
    public float CellSize => _map.CellSize;
    public Vector2I GridSize => new(_map.Rows[0].Length, _map.Rows.Length);
    public bool TryGetBasePosition(uint team, out Vector3 position)
    {
        position = default;
        if (_map == null || team == 0 || team > _map.Bases.Length) return false;
        float[] coordinates = _map.Bases[(int)team - 1];
        position = new Vector3(coordinates[0], 0, coordinates[1]);
        return true;
    }
    public void CopyVisionObstacles(bool[] destination) => _visionBlocked.CopyTo(destination, 0);
    public bool IsTerrainBlocked(int x, int z) => _map == null || x < 0 || z < 0 ||
        x >= GridSize.X || z >= GridSize.Y || _visionBlocked[z * GridSize.X + x];
    // Map R cells and cells workers trimmed (ROAD) are both fast ground; both stay walkable and
    // transparent to vision. Only map roads refuse buildings: trimmed ground is open ground.
    public bool IsRoad(int x, int z) => IsMapRoad(x, z) || IsPaved(x, z);
    public bool IsMapRoad(int x, int z) => _map != null && x >= 0 && z >= 0 &&
        x < GridSize.X && z < GridSize.Y && _map.Rows[z][x] == 'R';
    public bool IsPaved(int x, int z) => _map != null && x >= 0 && z >= 0 &&
        x < GridSize.X && z < GridSize.Y && _paved[z * GridSize.X + x];

    // 칸당 한 픽셀. 나무의 전체 점유 영역과 벌목 후 빈 땅을 반영합니다.
    public Image CreateMinimapTerrainImage()
    {
        if (_map == null || _visionBlocked == null) return null;

        int width = _map.Rows[0].Length, height = _map.Rows.Length;
        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgb8);
        var groundColor = new Color("49783e");
        var roadColor = new Color("8b8e8c");
        var trimmedColor = new Color("7a6a52");
        var treeColor = new Color(0.13f, 0.22f, 0.17f);
        var wallColor = new Color(0.12f, 0.15f, 0.18f);
        for (int z = 0; z < height; z++)
            for (int x = 0; x < width; x++)
            {
                Vector2 center = GridOrigin + new Vector2(x + .5f, z + .5f) * CellSize;
                Color color = _map.Rows[z][x] == '#' ? wallColor : _map.Rows[z][x] == 'W' ? new Color("727d80") :
                    _visionBlocked[z * width + x] ? treeColor :
                    IsOilfieldSurface(center) ? new Color("1b302e") :
                    IsMapRoad(x, z) ? roadColor : IsPaved(x, z) ? trimmedColor : groundColor;
                image.SetPixel(x, z, color);
            }
        return image;
    }

    private bool IsOilfieldSurface(Vector2 position)
    {
        foreach (var field in _map.OilFields)
            if (field.Contains(position)) return true;
        return false;
    }

    public bool TryGetOilFieldCenter(Vector3 position, out Vector3 center)
    {
        center = default;
        if (_map == null || !position.IsFinite()) return false;
        bool found = false;
        float nearestDistance = float.PositiveInfinity;
        foreach (var field in _map.OilFields)
            if (field.Contains(new Vector2(position.X, position.Z)))
            {
                Vector3 candidate = new(field.Center[0], 0, field.Center[1]);
                float distance = new Vector2(position.X - candidate.X, position.Z - candidate.Z).LengthSquared();
                if (distance >= nearestDistance) continue;
                center = candidate;
                nearestDistance = distance;
                found = true;
            }
        return found;
    }

    public sealed class MapFile
    {
        public string Name { get; set; }
        public float OriginX { get; set; }
        public float OriginZ { get; set; }
        public float CellSize { get; set; }
        public int TreeAmount { get; set; }
        public int TreeSize { get; set; } = 1;
        public float[][] Bases { get; set; }
        public string[] Rows { get; set; }
        public MapLane[] Lanes { get; set; } = Array.Empty<MapLane>();
        public MapActivityArea[] ActivityAreas { get; set; } = Array.Empty<MapActivityArea>();
        public MapOilField[] OilFields { get; set; } = Array.Empty<MapOilField>();
    }

    // A derrick claims the exact center; the ellipse defines its cursor snap area.
    public sealed class MapOilField
    {
        public string Id { get; set; }
        public float[] Center { get; set; }
        public float[] Radii { get; set; }
        public bool IsValid() => !string.IsNullOrWhiteSpace(Id) &&
            Center is { Length: 2 } && Center.All(float.IsFinite) &&
            Radii is { Length: 2 } && Radii.All(r => float.IsFinite(r) && r > 0);
        public bool Contains(Vector2 position) =>
            ((position - new Vector2(Center[0], Center[1])) / new Vector2(Radii[0], Radii[1])).LengthSquared() <= 1;
    }

    public sealed class MapLane
    {
        public string Name { get; set; }
    }

    public sealed class MapActivityArea
    {
        public string Id { get; set; }
        public string Kind { get; set; }
        public float[] Center { get; set; }
        public float[] Radii { get; set; }
        public float[][] Entrances { get; set; } = Array.Empty<float[]>();
        public float EntranceWidth { get; set; }

        public bool IsValid() => !string.IsNullOrWhiteSpace(Id) && (Kind is "event" or "jungle" or "spawn") &&
            IsPoint(Center) && IsPoint(Radii) && Radii.All(radius => radius > 0) &&
            Entrances != null && Entrances.All(IsPoint) && float.IsFinite(EntranceWidth) &&
            EntranceWidth >= 0 && (Entrances.Length == 0 || EntranceWidth > 0);

        private static bool IsPoint(float[] point) =>
            point != null && point.Length == 2 && point.All(float.IsFinite);

        public bool Contains(Vector2 position)
        {
            var center = new Vector2(Center[0], Center[1]);
            var offset = position - center;
            var normalized = new Vector2(offset.X / Radii[0], offset.Y / Radii[1]);
            if (normalized.LengthSquared() <= 1) return true;
            float halfWidth = EntranceWidth * 0.5f;
            foreach (var entrance in Entrances)
            {
                var segment = new Vector2(entrance[0], entrance[1]) - center;
                float lengthSquared = segment.LengthSquared();
                float progress = lengthSquared > 0 ? Mathf.Clamp(offset.Dot(segment) / lengthSquared, 0, 1) : 0;
                if (position.DistanceSquaredTo(center + segment * progress) <= halfWidth * halfWidth) return true;
            }
            return false;
        }
    }

    public override void _Ready()
    {
        try { LoadLocalMap(); }
        catch (Exception error) { Fail(Lang.F("맵 로드 실패: {0}", error.Message)); }
    }

    public void LoadLocalMap()
    {
        byte[] bytes = FileAccess.GetFileAsBytes(MapPath);
        var map = JsonSerializer.Deserialize<MapFile>(bytes,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (map?.Rows == null || map.Rows.Length == 0 || string.IsNullOrEmpty(map.Rows[0]) ||
            !float.IsFinite(map.OriginX) || !float.IsFinite(map.OriginZ) ||
            !float.IsFinite(map.CellSize) || map.CellSize <= 0 || map.TreeAmount <= 0 ||
            (map.TreeSize != 1 && map.TreeSize != 2) ||
            string.IsNullOrWhiteSpace(map.Name) || map.Bases == null || map.Bases.Length == 0 ||
            map.Bases.Any(b => b == null || b.Length != 2 || b.Any(v => !float.IsFinite(v))) ||
            map.Rows.Any(r => r == null || r.Length != map.Rows[0].Length || r.Any(c => c != '#' && c != '.' && c != 'T' && c != 'R' && c != 'W')))
            throw new InvalidOperationException(Lang.T("잘못된 맵 형식"));

        if (map.ActivityAreas == null || map.ActivityAreas.Any(area => area == null || !area.IsValid()))
            throw new InvalidOperationException(Lang.T("잘못된 이벤트·정글 구역 형식"));
        if (map.OilFields == null || map.OilFields.Any(field => field == null || !field.IsValid()) ||
            map.OilFields.Select(field => field.Id).Distinct(StringComparer.Ordinal).Count() != map.OilFields.Length ||
            map.OilFields.Select(field => (field.Center[0], field.Center[1])).Distinct().Count() != map.OilFields.Length)
            throw new InvalidOperationException(Lang.T("잘못된 유전 지형 형식"));

        var occupied = new bool[map.Rows.Length, map.Rows[0].Length];
        for (int z = 0; z < map.Rows.Length; z++)
            for (int x = 0; x < map.Rows[z].Length; x++)
                if (map.Rows[z][x] == 'T')
                    for (int dz = 0; dz < map.TreeSize; dz++)
                        for (int dx = 0; dx < map.TreeSize; dx++)
                        {
                            int cx = x + dx, cz = z + dz;
                            if (cz >= map.Rows.Length || cx >= map.Rows[0].Length ||
                                map.Rows[cz][cx] == '#' || map.Rows[cz][cx] == 'R' || map.Rows[cz][cx] == 'W' || occupied[cz, cx])
                                throw new InvalidOperationException(Lang.T("나무 점유 영역이 겹치거나 도로·맵 밖입니다."));
                            occupied[cz, cx] = true;
                        }

        _map = map;
        MapHash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        IsSynchronized = false;
        _accepted = false;
        SyncError = null;
        foreach (Node child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
        using var builder = (RefCounted)GD.Load<GDScript>("res://maps/TerrainBuilder.gd").New();
        // Release native JSON variants while the engine is alive, including on headless shutdown.
        using var mapData = Json.ParseString(Encoding.UTF8.GetString(bytes));
        using var generated = builder.Call("generate", mapData);
        Node3D terrain = generated.As<Node3D>();
        AddChild(terrain);
        _paved = new bool[map.Rows.Length * map.Rows[0].Length];
        _felled = Image.CreateEmpty(GridSize.X, GridSize.Y, false, Image.Format.R8);
        _felledTexture = ImageTexture.CreateFromImage(_felled);
        var floor = terrain.GetNode<MeshInstance3D>("TerrainSurface");
        ((ShaderMaterial)floor.Mesh.SurfaceGetMaterial(0)).SetShaderParameter("felled_mask", _felledTexture);
        CreateOverlays(terrain);
        foreach (var area in map.ActivityAreas.Where(a=>a.Kind=="spawn"))
        {
            Vector3 center=new(area.Center[0],0,area.Center[1]);
            uint team=(uint)Enumerable.Range(0,map.Bases.Length).MinBy(i=>center.DistanceSquaredTo(new Vector3(map.Bases[i][0],0,map.Bases[i][1])))+1;
            var zone=new SpawnZoneView { Name=area.Id,Position=center,Team=team,Radii=new Vector2(area.Radii[0],area.Radii[1]) };
            AddChild(zone);
        }
        ResetTrees();
    }

    public void SetLocalTeam(uint team)
    { foreach (Node child in GetChildren()) if (child is SpawnZoneView zone) zone.SetLocalTeam(team); }

    // 네 수종을 섞되 2×2 격자에서 줄무늬가 지지 않도록 좌표를 섞습니다. 참나무·소나무·자작나무가
    // 2/7씩, 다듬은 피나무는 1/7입니다.
    // 외형만 정하며 서버 판정과는 무관합니다.
    private static uint TreeVariant(int x, int z)
    {
        uint h = (uint)x * 0x9E3779B1u ^ (uint)z * 0x85EBCA77u;
        h ^= h >> 15;
        h *= 0x2C1B3C6Du;
        h ^= h >> 12;
        uint bucket = h % 7;
        return bucket == 6 ? 3u : bucket / 2;
    }

    private void ResetTrees()
    {
        _felled.Fill(Colors.Black);
        _felledTexture.Update(_felled);
        _visionBlocked = new bool[_map.Rows.Length * _map.Rows[0].Length];
        for (int z = 0; z < _map.Rows.Length; z++)
            for (int x = 0; x < _map.Rows[z].Length; x++)
                if (_map.Rows[z][x] == '#' || _map.Rows[z][x] == 'W') _visionBlocked[z * _map.Rows[0].Length + x] = true;
        OcclusionVersion++;
        Resources.Clear();
        for (int z = 0; z < _map.Rows.Length; z++)
            for (int x = 0; x < _map.Rows[z].Length; x++)
                if (_map.Rows[z][x] == 'T')
                    SpawnTree(x, z);
    }

    // 맵 처음 양의 나무를 (x, z) 칸에 세웁니다. 맵을 받을 때(재접속 포함) 씁니다.
    private void SpawnTree(int x, int z)
    {
        SetTreeObstacle(x, z, true);
        var tree = Resources.SpawnOrUpdate(TreeId(x, z), TreeVariant(x, z), TreeCenter(x, z));
        if (tree == null) throw new InvalidOperationException(Lang.T("나무 씬이 지정되지 않았습니다."));
        tree.SetAmount(_map.TreeAmount);
        RefreshTreeOutline(x, z);
    }

    private uint TreeId(int x, int z) => checked((uint)(z * _map.Rows[0].Length + x + 1));

    private Vector3 TreeCenter(int x, int z) => new(
        _map.OriginX + (x + _map.TreeSize * 0.5f) * _map.CellSize, 0,
        _map.OriginZ + (z + _map.TreeSize * 0.5f) * _map.CellSize);

    public bool AcceptMap(string[] parts)
    {
        IsSynchronized = false;
        _accepted = false;
        if (_map == null || parts.Length != 3 || parts[1] != "2" || parts[2] != MapHash)
            return Fail(Lang.T("서버와 맵 파일 또는 맵 프로토콜이 다릅니다. 같은 maps/test.json을 사용하세요."));
        ResetTrees(); // 재접속 시 기본 상태에서 현재 변경분을 다시 적용합니다.
        ResetRoads();
        ResetLoggingZone();
        SyncError = null;
        _accepted = true;
        return true;
    }

    public bool ApplyTree(string[] parts)
    {
        if (!_accepted || parts.Length != 3 || !uint.TryParse(parts[1], out uint id) ||
            !int.TryParse(parts[2], out int amount) || amount < 0 || amount > _map.TreeAmount ||
            id == 0 || id > (long)_map.Rows.Length * _map.Rows[0].Length)
            return Fail(Lang.T("잘못된 TREE 메시지"));
        int index = (int)id - 1;
        if (_map.Rows[index / _map.Rows[0].Length][index % _map.Rows[0].Length] != 'T')
            return Fail(Lang.T("맵에 없는 나무 ID"));
        if (amount == 0)
        {
            Resources.Remove(id);
            _felled.FillRect(new Rect2I(index % GridSize.X, index / GridSize.X, _map.TreeSize, _map.TreeSize), Colors.White);
            if (!_felledPending)
            {
                _felledPending = true;
                Callable.From(FlushFelled).CallDeferred();
            }
            SetTreeObstacle(index % _map.Rows[0].Length, index / _map.Rows[0].Length, false);
            OcclusionVersion++;
        }
        else if (Resources.TryGetResource(id, out ResourceNode tree))
            tree.SetAmount(amount);
        else
            return Fail(Lang.T("제거된 나무의 자원량 변경"));
        return true;
    }

    // Collapse simultaneous harvests and reconnect tombstones into one upload.
    private void FlushFelled()
    {
        _felledPending = false;
        _felledTexture.Update(_felled);
    }

    // ROAD cx cz cells: a worker trimmed cells x cells from (cx, cz). Trimmed ground never goes away yet (0 is kept for that).
    public bool ApplyRoad(string[] parts)
    {
        if (!_accepted || parts.Length != 4 ||
            !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int pieceCells) || pieceCells < 1 ||
            !int.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int cx) ||
            !int.TryParse(parts[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int cz) ||
            cx < 0 || cz < 0 || cx + pieceCells > GridSize.X || cz + pieceCells > GridSize.Y)
            return Fail(Lang.T("잘못된 ROAD 메시지"));
        for (int z = cz; z < cz + pieceCells; z++)
            for (int x = cx; x < cx + pieceCells; x++)
            {
                _paved[z * GridSize.X + x] = true;
                _builtRoads?.SetRoad(new Vector2I(x, z), BuiltRoads.RoadState.Done);
            }
        RoadsChanged?.Invoke();
        return true;
    }

    public event Action RoadsChanged;

    // 작업판의 길 조각(JOB 종류 2): 깔기 전에는 말뚝과 줄(계획)로 보입니다. 이미 깐 칸은 그대로 둡니다.
    public void SetPlannedRoad(Vector2I piece, int pieceCells, bool planned)
    {
        if (!_accepted || _builtRoads == null || pieceCells < 1) return;
        for (int z = piece.Y; z < piece.Y + pieceCells; z++)
            for (int x = piece.X; x < piece.X + pieceCells; x++)
            {
                var cell = new Vector2I(x, z);
                if (x < 0 || z < 0 || x >= GridSize.X || z >= GridSize.Y || _paved[z * GridSize.X + x]) continue;
                _builtRoads.SetRoad(cell, planned ? BuiltRoads.RoadState.Planned : BuiltRoads.RoadState.None);
            }
    }

    public BuiltRoads.RoadState RoadOverlayState(Vector2I cell) => _builtRoads?.GetRoad(cell) ?? BuiltRoads.RoadState.None;

    private void ResetRoads()
    {
        bool any = false;
        for (int z = 0; z < GridSize.Y; z++)
            for (int x = 0; x < GridSize.X; x++)
            {
                if (!_paved[z * GridSize.X + x]) continue;
                _paved[z * GridSize.X + x] = false;
                any = true;
            }
        _builtRoads?.Clear();
        if (any) RoadsChanged?.Invoke();
    }

    private void SetTreeObstacle(int x, int z, bool blocked)
    {
        for (int dz = 0; dz < _map.TreeSize; dz++)
            for (int dx = 0; dx < _map.TreeSize; dx++)
                _visionBlocked[(z + dz) * _map.Rows[0].Length + x + dx] = blocked;
    }

    public bool CompleteSync()
    {
        if (!_accepted) return Fail(Lang.T("맵 확인 전 동기화 완료 메시지"));
        IsSynchronized = true;
        return true;
    }

    public void StopSync() { _accepted = false; IsSynchronized = false; }

    private bool Fail(string message)
    {
        StopSync();
        SyncError = message;
        return false;
    }
}
