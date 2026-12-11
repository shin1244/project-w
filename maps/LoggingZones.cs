using Godot;

// 림월드식 구역 표시(채집·벌목 구역마다 한 장). 구역 칸은 옅은 빗금과 테두리(채집은 황동색, 벌목은
// SetZoneColor로 정한 색), 끌어서 지정하는 동안은 더할 칸을 밝게, 뺄 칸을 붉게 미리 보여 줍니다.
// 표시만 하며, 구역은 서버가 정합니다.
public partial class LoggingZones : CellMaskLayer
{
    private static readonly Shader ZoneShader = GD.Load<Shader>("res://maps/materials/LoggingZone.gdshader");
    protected override Shader LayerShader => ZoneShader;

    private Rect2I _preview;
    private bool _previewRemoves;

    public void SetZone(Vector2I cell, bool inZone)
    {
        Color value = GetCell(cell);
        value.R = inZone ? 1f : 0f;
        SetCell(cell, value);
    }

    public bool IsZone(Vector2I cell) => GetCell(cell).R > .5f;

    public void SetZoneColor(Color color) => (MaterialOverride as ShaderMaterial)?.SetShaderParameter("zone_color", color);

    // 끌어서 지정하는 사각형. size가 0이면 미리보기를 지웁니다.
    public void SetPreview(Rect2I cells, bool removes)
    {
        // 미리보기는 매 프레임 갱신되므로 같은 사각형이면 칸을 다시 칠하지 않습니다.
        if (cells == _preview && removes == _previewRemoves) return;
        PaintPreview(_preview, false);
        _preview = cells;
        _previewRemoves = removes;
        PaintPreview(_preview, true);
    }

    public void ClearPreview() => SetPreview(new Rect2I(), false);

    // 지휘관이 구역 도구를 쥐었거나 노동자를 골랐을 때만 진하게 보여 주고, 평소에는 옅게 둡니다.
    public void SetEmphasis(bool emphasized) =>
        (MaterialOverride as ShaderMaterial)?.SetShaderParameter("emphasis", emphasized ? 1f : 0f);

    private void PaintPreview(Rect2I area, bool on)
    {
        for (int z = area.Position.Y; z < area.End.Y; z++)
            for (int x = area.Position.X; x < area.End.X; x++)
            {
                var cell = new Vector2I(x, z);
                Color value = GetCell(cell);
                value.G = on && !_previewRemoves ? 1f : 0f;
                value.B = on && _previewRemoves ? 1f : 0f;
                SetCell(cell, value);
            }
    }
}
