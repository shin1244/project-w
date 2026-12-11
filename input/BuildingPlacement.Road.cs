using Godot;
using System;
using System.Collections.Generic;

// 길 깔기: 건설 메뉴의 W(길)를 누른 뒤 땅을 눌러 끌고 놓으면, 그 선을 따라 길 조각 목록을 ROAD로 보냅니다.
// 조각은 맵 원점에서 조각 크기 격자에 맞춰 이어진 선끼리 칸이 어긋나지 않게 합니다. 최종 판정은 서버가 합니다.
public partial class BuildingPlacement
{
    public enum RoadPieceState { Open, Paved, Blocked }

    public bool PlacingRoad => Active && _road;
    public IReadOnlyList<Vector2I> RoadPieces => _roadOpen;
    private bool _road;
    private Vector2I? _roadAnchor;
    private readonly List<Vector2I> _roadOpen = new();
    private readonly List<MeshInstance3D> _roadMarks = new();
    private StandardMaterial3D _roadOpenMaterial, _roadBlockedMaterial, _roadPavedMaterial;

    public bool BeginRoad()
    {
        Cancel();
        if (!Map.IsSynchronized || !TryBoardWorker(out uint worker))
        {
            Notice(Lang.T("지휘관만 건설을 맡길 수 있습니다."), true);
            return false;
        }
        if (Buildings.RoadTerms == null)
        {
            Notice(Lang.T("다듬기 정보 수신 대기"), true);
            return false;
        }
        Active = true;
        _road = true;
        _worker = worker;
        _tunnel = 0;
        UpdatePreview(GetViewport().GetMousePosition());
        return true;
    }

    // 왼쪽 버튼을 누른 곳의 조각이 선의 시작입니다. 놓을 때 TryPlace가 보냅니다.
    public void StartRoadStroke(Vector2 screenPosition)
    {
        if (!PlacingRoad || Buildings.RoadTerms is not RoadDefinition terms || !GroundPoint(screenPosition, out Vector3 point)) return;
        _roadAnchor = PieceAt(point, terms.PieceCells);
        UpdatePreview(screenPosition);
    }

    private void UpdateRoadPreview(Vector2 screenPosition)
    {
        _preview.Hide();
        _roadOpen.Clear();
        if (Buildings.RoadTerms is not RoadDefinition terms) { Cancel(); return; }
        if (!GroundPoint(screenPosition, out Vector3 point))
        {
            HideRoadMarks(0);
            BlockReason = Lang.T("전장에서 다듬을 곳을 선택하세요.");
            SetStatus(BlockReason, false);
            return;
        }
        Vector2I end = PieceAt(point, terms.PieceCells);
        List<Vector2I> line = RoadLine(_roadAnchor ?? end, end, terms.PieceCells, terms.MaxPieces);
        int shown = 0;
        string blocked = null;
        foreach (Vector2I piece in line)
        {
            RoadPieceState state = PieceState(piece, terms.PieceCells, out string reason);
            if (state == RoadPieceState.Open) _roadOpen.Add(piece);
            else if (state == RoadPieceState.Blocked) blocked ??= reason;
            ShowRoadMark(shown++, piece, terms.PieceCells, state);
        }
        HideRoadMarks(shown);
        long wood = terms.Wood * _roadOpen.Count, oil = terms.Oil * _roadOpen.Count;
        BlockReason = _roadOpen.Count == 0 ? blocked ?? Lang.T("이미 다듬은 땅이거나 도로입니다.") :
            Buildings.CommanderWood < terms.Wood ? Lang.T("목재 부족") :
            Buildings.CommanderOil < terms.Oil ? Lang.T("기름 부족") : null;
        CanPlace = BlockReason == null;
        string cost = oil > 0 ? Lang.F("목재 {0} · 기름 {1}", wood, oil) : Lang.F("목재 {0}", wood);
        string action = _roadAnchor == null
            ? Lang.T("다듬기 · 눌러서 끌고 놓으면 맡김")
            : Lang.F("다듬기 {0}조각 · {1} · 놓으면 맡김", _roadOpen.Count, cost);
        SetStatus(CanPlace ? Lang.F("{0} · 우클릭/Esc: 취소", action) : Lang.F("건설 불가: {0}", BlockReason), !CanPlace);
    }

    private bool TryPlaceRoad(Vector2 screenPosition)
    {
        if (_roadAnchor == null) StartRoadStroke(screenPosition);
        UpdatePreview(screenPosition);
        if (!CanPlace) { _roadAnchor = null; return false; }
        var pieces = new List<Vector2I>(_roadOpen);
        if (!Units.RequestRoad(_worker, pieces)) { Cancel(); return false; }
        Cancel();
        Notice(Lang.F("다듬기 {0}조각을 맡겼습니다.", pieces.Count), false);
        return true;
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

    // 조각의 왼쪽 아래 칸. 조각 크기 격자에 맞춥니다.
    private Vector2I PieceAt(Vector3 point, int cells)
    {
        int x = Mathf.FloorToInt((point.X - Map.GridOrigin.X) / Map.CellSize);
        int z = Mathf.FloorToInt((point.Z - Map.GridOrigin.Y) / Map.CellSize);
        return new Vector2I(Mathf.FloorToInt(x / (float)cells) * cells, Mathf.FloorToInt(z / (float)cells) * cells);
    }

    // 두 조각 사이를 변으로 이어진 조각들로 잇습니다(대각선으로만 닿는 조각이 없도록). 최대 max개.
    public static List<Vector2I> RoadLine(Vector2I from, Vector2I to, int cells, int max)
    {
        var line = new List<Vector2I> { from };
        int dx = Math.Abs(to.X - from.X) / cells, dz = Math.Abs(to.Y - from.Y) / cells;
        int sx = Math.Sign(to.X - from.X) * cells, sz = Math.Sign(to.Y - from.Y) * cells;
        int ix = 0, iz = 0;
        Vector2I at = from;
        while ((ix < dx || iz < dz) && line.Count < max)
        {
            // Step along the axis whose next cell border the straight line crosses first.
            if (iz >= dz || (ix < dx && (ix + .5) * dz < (iz + .5) * dx)) { at.X += sx; ix++; }
            else { at.Y += sz; iz++; }
            line.Add(at);
        }
        return line;
    }

    public RoadPieceState PieceState(Vector2I piece, int cells, out string reason)
    {
        reason = null;
        if (piece.X < 0 || piece.Y < 0 || piece.X + cells > Map.GridSize.X || piece.Y + cells > Map.GridSize.Y)
        {
            reason = Lang.T("맵 밖에는 지을 수 없습니다.");
            return RoadPieceState.Blocked;
        }
        bool paved = true;
        for (int z = piece.Y; z < piece.Y + cells; z++)
            for (int x = piece.X; x < piece.X + cells; x++)
            {
                if (Map.IsTerrainBlocked(x, z))
                {
                    reason = Lang.T("벽이나 나무가 있는 곳에는 지을 수 없습니다.");
                    return RoadPieceState.Blocked;
                }
                paved &= Map.IsRoad(x, z);
            }
        if (paved) return RoadPieceState.Paved;
        var area = new Rect2(Map.GridOrigin + (Vector2)piece * Map.CellSize, Vector2.One * cells * Map.CellSize);
        if (GodotObject.IsInstanceValid(Buildings))
            foreach (Building building in Buildings.LiveBuildings)
                if (BuildingFootprint.Overlaps(area, BuildingFootprint.Corners(building)))
                {
                    reason = Lang.T("다른 건물과 겹칩니다.");
                    return RoadPieceState.Blocked;
                }
        return RoadPieceState.Open;
    }

    private void ShowRoadMark(int index, Vector2I piece, int cells, RoadPieceState state)
    {
        _roadOpenMaterial ??= RoadMaterial(new Color(PlacementPreviewImage.Blueprint, .45f));
        _roadBlockedMaterial ??= RoadMaterial(new Color(1f, .4f, .35f, .5f));
        _roadPavedMaterial ??= RoadMaterial(new Color(.8f, .8f, .8f, .18f));
        while (_roadMarks.Count <= index)
        {
            var mark = new MeshInstance3D { Name = $"RoadMark{_roadMarks.Count}", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(mark);
            _roadMarks.Add(mark);
        }
        MeshInstance3D m = _roadMarks[index];
        float side = cells * Map.CellSize;
        if (m.Mesh is not PlaneMesh plane || plane.Size.X != side) m.Mesh = new PlaneMesh { Size = new Vector2(side, side) };
        m.MaterialOverride = state switch
        {
            RoadPieceState.Open => _roadOpenMaterial,
            RoadPieceState.Blocked => _roadBlockedMaterial,
            _ => _roadPavedMaterial
        };
        Vector2 center = Map.GridOrigin + ((Vector2)piece + Vector2.One * cells * .5f) * Map.CellSize;
        m.GlobalPosition = new Vector3(center.X, .06f, center.Y);
        m.Show();
    }

    private void HideRoadMarks(int from)
    {
        for (int i = from; i < _roadMarks.Count; i++) _roadMarks[i].Hide();
    }

    private static StandardMaterial3D RoadMaterial(Color color) => new()
    {
        AlbedoColor = color,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    private void EndRoad()
    {
        _road = false;
        _roadAnchor = null;
        _roadOpen.Clear();
        HideRoadMarks(0);
    }
}
