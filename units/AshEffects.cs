using Godot;

// ASH의 증기 배출구와 수리하는 자리의 효과. 언제 내는지는 AshRig가 정한다.
//  - 이동 모드: 용접 부리가 닿은 자리에 불똥과 민트색 빛, 고쳐지는 아군에게 옅은 약품 증기.
//  - 현장 모드: 갈고리가 위에서 약품 증기를 뿌리고, 발밑 금색 고리가 연결된 아군의 강화를 알린다.
public sealed class AshEffects
{
    private static readonly Color Mint = new("5fe3d0");
    private readonly CpuParticles3D _sparks, _vapour, _spray;
    private readonly MeshInstance3D _glow, _stream, _ring;

    public readonly CpuParticles3D Stack, LeftValve, RightValve, Skirt;

    public AshEffects(Node3D rig, Node3D body)
    {
        Stack = SteamEffects.Steam(body, new Vector3(.5f, 1.95f, .5f), Vector3.Up, 9, .44f, 2.2f, 3.6f);
        LeftValve = SteamEffects.Steam(body, new Vector3(-.85f, .15f, .3f), new Vector3(-1, .25f, .3f), 26, .5f, 5.5f, 9.5f);
        RightValve = SteamEffects.Steam(body, new Vector3(.85f, .15f, .3f), new Vector3(1, .25f, .3f), 26, .5f, 5.5f, 9.5f);
        Skirt = SteamEffects.Skirt(rig, .6f, 34, .66f, 3.2f, 6.4f);

        _sparks = SteamEffects.Chips(rig, .05f, .05f, SteamEffects.Glow("ffcf6a"), 30, .42f, Vector3.Up, 70, 2.5f, 6, 15);
        _sparks.OneShot = false;
        _sparks.Explosiveness = .25f;
        _vapour = Medicine(rig, 20, .66f, .6f, 1.5f);
        _vapour.EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere;
        _spray = Medicine(rig, 30, .42f, 3.2f, 5);
        _spray.Direction = Vector3.Down;
        _spray.Spread = 26;
        _spray.Gravity = Vector3.Zero;
        _spray.Lifetime = .45f;

        _glow = Shape(rig, "Glow", SteamImpact.FlashMesh, "c4fff4");
        _stream = Shape(rig, "Stream", new CylinderMesh { TopRadius = 1, BottomRadius = 1, Height = 1, RadialSegments = 8 }, "5fe3d0");
        _ring = Shape(rig, "BuffRing", new TorusMesh { InnerRadius = .9f, OuterRadius = 1, Rings = 40, RingSegments = 4 }, "ffd37a");
        // 부리와 갈고리가 닿은 자리는 아군의 부품에 가려져도 보인다.
        var glow = (StandardMaterial3D)_glow.MaterialOverride;
        glow.NoDepthTest = true;
        glow.BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled;
        glow.BillboardKeepScale = true;
        foreach (Node3D node in new Node3D[] { _sparks, _vapour, _spray, _glow, _stream, _ring }) node.TopLevel = true;
    }

    private static CpuParticles3D Medicine(Node3D parent, int amount, float size, float slow, float fast)
    {
        CpuParticles3D puff = SteamEffects.Steam(parent, Vector3.Zero, Vector3.Up, amount, size, slow, fast);
        var ramp = new Gradient();
        ramp.SetColor(0, new Color(Mint, .62f));
        ramp.SetColor(1, new Color(Mint, 0));
        puff.ColorRamp = ramp;
        // 고치는 아군이 걸으면 증기도 함께 간다.
        puff.LocalCoords = true;
        return puff;
    }

    private static MeshInstance3D Shape(Node3D parent, string name, Mesh mesh, string color)
    {
        var shape = new MeshInstance3D
        {
            Name = name, Mesh = mesh, MaterialOverride = SteamEffects.Glow(color), Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(shape);
        return shape;
    }

    // from은 부리나 갈고리 끝, at은 고치는 자리, foot은 아군이 선 땅(모두 세계 좌표). power는 지금 붙들고 고치는 정도(0..1).
    public void Repair(Vector3 from, Vector3 at, Vector3 foot, float radius, float scale, float power, bool site, float time)
    {
        bool working = power > .35f;
        _sparks.GlobalPosition = at;
        _sparks.Emitting = working;
        _vapour.GlobalPosition = foot + Vector3.Up * ((at.Y - foot.Y) * .6f);
        _vapour.EmissionSphereRadius = radius * .8f;
        _vapour.Emitting = working;
        _spray.GlobalPosition = from;
        _spray.Direction = site ? Vector3.Down : Vector3.Up;
        _spray.Emitting = working;

        float flicker = .75f + .25f * Mathf.Sin(time * 47) * Mathf.Sin(time * 31);
        _glow.Visible = power > .05f;
        _glow.Transparency = .12f;
        _glow.GlobalTransform = new Transform3D(Basis.FromScale(Vector3.One * Mathf.Max(.01f, .42f * scale * power * flicker)), at);

        Vector3 gap = at - from;
        float length = gap.Length();
        // 팔이나 붐이 닿지 못한 거리만 약품 줄기가 잇는다.
        _stream.Visible = working && length > .3f * scale;
        if (_stream.Visible)
        {
            float width = .05f * scale * flicker;
            _stream.Transparency = .3f;
            _stream.GlobalTransform = new Transform3D(
                new Basis(new Quaternion(Vector3.Up, gap / length)) * Basis.FromScale(new Vector3(width, length, width)), (from + at) * .5f);
        }
        _ring.Visible = site && working;
        float size = radius * (1.25f + .05f * Mathf.Sin(time * 5));
        _ring.Transparency = .25f;
        _ring.GlobalTransform = new Transform3D(Basis.FromScale(new Vector3(size, .3f, size)), foot + Vector3.Up * .08f);
    }

    public void Rest()
    {
        foreach (CpuParticles3D puff in new[] { _sparks, _vapour, _spray }) puff.Emitting = false;
        foreach (MeshInstance3D shape in new[] { _glow, _stream, _ring }) shape.Visible = false;
    }

    // 죽으면 배출구를 닫는다. 이미 나온 증기는 제 수명대로 사라진다.
    public void Stop()
    {
        foreach (CpuParticles3D vent in new[] { Stack, LeftValve, RightValve }) vent.Emitting = false;
        Rest();
    }
}
