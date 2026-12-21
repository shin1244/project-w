using Godot;

// The pilot uses a pellet, the walker reuses its baked bar. Both are visual cues only.
public partial class PneumaticPelletFlight : Node3D
{
    private Vector3 _start, _end;
    private Node3D _target;
    private float _age, _duration, _arc;
    private static readonly SphereMesh PelletMesh = new() { Radius = .035f, Height = .07f, RadialSegments = 8, Rings = 4 };
    private static readonly StandardMaterial3D PelletMaterial = new()
    {
        AlbedoColor = new Color("d8d1ad"), Metallic = .7f, Roughness = .35f,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
    };

    public void Launch(Vector3 start, Vector3 end, Node3D target, MeshInstance3D bar = null, bool mortar = false, float elevation = .86f)
    {
        TopLevel = true; _start = start; _end = end; _target = target;
        _duration = Mathf.Clamp(start.DistanceTo(end) / 42, .075f, .24f);
        if (mortar)
        {
            float range = (end-start).Slide(Vector3.Up).Length();
            // Leave along the rack's elevation: a close target gets a flat arc, a far one a high lob.
            _arc = Mathf.Max(.15f, (range * Mathf.Tan(elevation) + start.Y - end.Y) * .25f);
            _duration = Mathf.Clamp(range / 13f,.32f,.84f);
        }
        GlobalPosition = start;
        if (start.DistanceSquaredTo(end) > .0001f)
            LookAt(end, Mathf.Abs((end - start).Normalized().Dot(Vector3.Up)) > .98f ? Vector3.Right : Vector3.Up);
        if (mortar) Orient(0);
        AddChild(new MeshInstance3D { Name = bar == null ? "Pellet" : "Rebar",
            Mesh = bar?.Mesh ?? PelletMesh, MaterialOverride = bar == null ? PelletMaterial : null,
            Scale = bar?.GlobalBasis.Scale ?? new Vector3(1, 1, 2.4f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(new ProjectileTrail { Name = "Trail", Life = .05f, Width = .07f, HeadColor = new Color(.95f, .97f, 1f, .85f) });
    }

    private void Orient(float t)
    {
        var tangent = _end - _start + Vector3.Up * (4 * _arc * (1-2*t));
        if (!tangent.IsZeroApprox())
            LookAt(GlobalPosition+tangent, Mathf.Abs(tangent.Normalized().Y) > .98f ? Vector3.Right : Vector3.Up);
    }

    public override void _Process(double delta)
    {
        if (_target == null || !GodotObject.IsInstanceValid(_target) || !_target.IsInsideTree()
            || !_target.IsVisibleInTree() || _target.IsQueuedForDeletion() || _target is Unit { IsDying: true }
            || GetParent() is not Unit shooter || shooter.IsDying || !shooter.IsVisibleInTree())
        { QueueFree(); return; }
        _age += (float)delta;
        float t = Mathf.Min(1, _age / _duration);
        GlobalPosition = _start.Lerp(_end, t) + Vector3.Up * (4*_arc*t*(1-t));
        if (_arc > 0) Orient(t);
        if (t >= 1) QueueFree();
    }
}
