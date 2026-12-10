using Godot;
using System.Collections.Generic;

// A short glowing streak behind a flying projectile (arrows, rifle pellets, workshop shells), so a
// shot reads as a bright line across the battle instead of a dot. It remembers where its parent
// flew during the last Life seconds and draws a camera-facing ribbon that narrows and fades toward
// the tail. Visual only. Unshaded and transparent, so block graphics leave it smooth.
public partial class ProjectileTrail : MeshInstance3D
{
    // How long a point stays in the streak; with the projectile's speed this sets the streak's length.
    public float Life { get; set; } = .1f;
    public float Width { get; set; } = .06f;
    public Color HeadColor { get; set; } = new(1f, .93f, .68f, .9f);
    // Off once the projectile has landed: the tail then catches up with the head and the streak ends.
    public bool Recording { get; set; } = true;

    private readonly List<(Vector3 Position, float Time)> _points = new();
    private ImmediateMesh _mesh;
    private StandardMaterial3D _material;
    private float _clock;

    public override void _Ready()
    {
        TopLevel = true;
        GlobalTransform = Transform3D.Identity;
        CastShadow = ShadowCastingSetting.Off;
        _mesh = new ImmediateMesh();
        _material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            DisableReceiveShadows = true
        };
        Mesh = _mesh;
        MaterialOverride = _material;
        if (GetParent() is Node3D owner) _points.Add((owner.GlobalPosition, 0));
    }

    public override void _Process(double delta)
    {
        _clock += (float)delta;
        if (Recording && GetParent() is Node3D owner) _points.Add((owner.GlobalPosition, _clock));
        while (_points.Count > 0 && _clock - _points[0].Time > Life) _points.RemoveAt(0);
        Draw();
    }

    private void Draw()
    {
        _mesh.ClearSurfaces();
        if (_points.Count < 2 || GetViewport().GetCamera3D() is not { } camera) return;
        Vector3 toCamera = camera.GlobalBasis.Z;
        _mesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i < _points.Count; i++)
        {
            Vector3 point = _points[i].Position;
            Vector3 along = (i + 1 < _points.Count ? _points[i + 1].Position : point) - (i > 0 ? _points[i - 1].Position : point);
            Vector3 side = along.Cross(toCamera);
            if (side.LengthSquared() < 1e-8f) side = camera.GlobalBasis.X;
            // 1 at the head, 0 at the tail end of the streak.
            float fresh = 1 - Mathf.Clamp((_clock - _points[i].Time) / Life, 0, 1);
            side = side.Normalized() * Width * (.25f + .75f * fresh) * .5f;
            var color = new Color(HeadColor.R, HeadColor.G, HeadColor.B, HeadColor.A * fresh * fresh);
            _mesh.SurfaceSetColor(color);
            _mesh.SurfaceAddVertex(point - side);
            _mesh.SurfaceSetColor(color);
            _mesh.SurfaceAddVertex(point + side);
        }
        _mesh.SurfaceEnd();
    }

    public override void _ExitTree()
    {
        _mesh?.ClearSurfaces();
    }
}
