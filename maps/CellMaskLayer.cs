using Godot;

// 지도 칸마다 색 하나를 담은 작은 텍스처를 셰이더에 넘기는 바닥 그림층입니다.
// 표시만 합니다. 어느 칸이 길이나 벌목 구역인지는 서버가 정하고, 연결하는 쪽이 칸을 알려 줍니다.
public abstract partial class CellMaskLayer : MeshInstance3D
{
    // 지면(y = 0) 바로 위. 이동·선택 판정에는 쓰지 않습니다.
    [Export] public float Lift { get; set; } = 0.012f;

    private Image _mask;
    private ImageTexture _texture;
    private bool _dirty;

    public Vector2I GridSize { get; private set; }
    public Vector2 Origin { get; private set; }
    public float CellSize { get; private set; } = 1f;

    protected abstract Shader LayerShader { get; }

    // MapWorld가 맵을 읽은 뒤 같은 원점·칸 크기·격자 크기로 한 번 부릅니다.
    public void Configure(Vector2 origin, float cellSize, Vector2I gridSize)
    {
        Origin = origin;
        CellSize = cellSize;
        GridSize = gridSize;
        _mask = Image.CreateEmpty(gridSize.X, gridSize.Y, false, Image.Format.Rgba8);
        _texture = ImageTexture.CreateFromImage(_mask);
        Vector2 size = new Vector2(gridSize.X, gridSize.Y) * cellSize;
        Mesh = new PlaneMesh { Size = size };
        Position = new Vector3(origin.X + size.X * .5f, Lift, origin.Y + size.Y * .5f);
        CastShadow = ShadowCastingSetting.Off;
        var material = new ShaderMaterial { Shader = LayerShader };
        material.SetShaderParameter("cells", _texture);
        material.SetShaderParameter("map_origin", origin);
        material.SetShaderParameter("cell_size", cellSize);
        material.SetShaderParameter("grid_size", gridSize);
        MaterialOverride = material;
    }

    public void Clear()
    {
        if (_mask == null) return;
        _mask.Fill(new Color(0, 0, 0, 0));
        _dirty = true;
    }

    public Vector2I CellAt(Vector3 world) => new(
        Mathf.FloorToInt((world.X - Origin.X) / CellSize), Mathf.FloorToInt((world.Z - Origin.Y) / CellSize));

    protected bool Contains(Vector2I cell) => _mask != null &&
        cell.X >= 0 && cell.Y >= 0 && cell.X < GridSize.X && cell.Y < GridSize.Y;

    protected Color GetCell(Vector2I cell) => Contains(cell) ? _mask.GetPixelv(cell) : new Color(0, 0, 0, 0);

    protected void SetCell(Vector2I cell, Color value)
    {
        if (!Contains(cell) || _mask.GetPixelv(cell) == value) return;
        _mask.SetPixelv(cell, value);
        _dirty = true;
    }

    // 한 프레임에 칸 여러 개가 바뀌어도 텍스처는 한 번만 올립니다.
    public override void _Process(double delta)
    {
        if (!_dirty) return;
        _dirty = false;
        _texture.Update(_mask);
    }
}
