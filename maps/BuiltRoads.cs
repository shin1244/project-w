using Godot;

// 노동자가 까는 길. 계획(말뚝과 줄) → 공사 중(석탄재 바닥 위로 포석이 차오름) → 완공(포석과 나무 경계목).
// 맵에 처음부터 있는 R 칸 길은 Ground.gdshader가 그리고, 이 층은 경기 중에 새로 생기는 길만 그립니다.
public partial class BuiltRoads : CellMaskLayer
{
    public enum RoadState { None, Planned, Building, Done }

    private static readonly Shader RoadShader = GD.Load<Shader>("res://maps/materials/BuiltRoad.gdshader");
    protected override Shader LayerShader => RoadShader;

    // progress는 Building에서만 씁니다(0 시작, 1 완공 직전). 서버가 보낸 지금 값을 그대로 넣습니다.
    public void SetRoad(Vector2I cell, RoadState state, float progress = 0f)
    {
        float encoded = state switch
        {
            RoadState.Planned => 1f / 3f,
            RoadState.Building => 2f / 3f,
            RoadState.Done => 1f,
            _ => 0f
        };
        SetCell(cell, new Color(encoded, state == RoadState.Building ? Mathf.Clamp(progress, 0f, 1f) : 1f, 0, 1));
    }

    public RoadState GetRoad(Vector2I cell) => Mathf.RoundToInt(GetCell(cell).R * 3f) switch
    {
        1 => RoadState.Planned,
        2 => RoadState.Building,
        3 => RoadState.Done,
        _ => RoadState.None
    };
}
