using Godot;

// 램머의 증기·먼지와 쇠공이 맞은 자리의 효과. 언제 내는지는 RammerRig가 정한다.
// 맞은 자리 효과는 기체가 돌거나 걸어도 그 땅에 남도록 TopLevel 노드 하나에 모은다.
public sealed class RammerEffects
{
    private const float CrackSeconds = 1.25f, RingSeconds = .42f, FlashSeconds = .09f;

    private static ArrayMesh _crackMesh, _starMesh;
    private static TorusMesh _ringMesh;
    private static StandardMaterial3D _crackMaterial, _starMaterial, _ringMaterial, _sparkMaterial, _stoneMaterial, _brakeMaterial;
    private static Gradient _dustRamp;

    private readonly Node3D _ground;
    private readonly MeshInstance3D _ring, _flash, _cracks;
    private readonly CpuParticles3D _wave, _rocks, _sparks, _smallDust;
    private float _age = 99;
    private bool _heavy;

    // 몸통에 붙은 배출구.
    public readonly CpuParticles3D Stack, SafetyValve, LeftValve, RightValve, WinchSteam, Brake;
    // 말뚝이 박힐 때 몸 아래에서 사방으로 터지는 증기.
    public readonly CpuParticles3D Skirt;

    public RammerEffects(Node3D rig, Node3D body)
    {
        Stack = Steam(body, new Vector3(-.52f, 3.05f, 1.1f), Vector3.Up, 9, .46f, 2.2f, 3.6f);
        SafetyValve = Steam(body, new Vector3(.08f, 2.72f, 1.05f), Vector3.Up, 8, .36f, 2.4f, 4);
        LeftValve = Steam(body, new Vector3(-.7f, .75f, 1), new Vector3(-1, .2f, .35f), 44, .66f, 6, 10.5f);
        RightValve = Steam(body, new Vector3(.75f, .8f, 1), new Vector3(.55f, .2f, 1), 44, .66f, 6, 10.5f);
        WinchSteam = Steam(body, new Vector3(1, 1.7f, .1f), new Vector3(.6f, 1, -.2f), 13, .36f, 1.8f, 3.2f);
        Skirt = Steam(rig, new Vector3(0, .75f, 0), Vector3.Right, 56, .88f, 3.5f, 7.5f);
        Skirt.OneShot = true;
        Skirt.Explosiveness = .92f;
        Skirt.Spread = 180;
        Skirt.Flatness = .93f;
        Skirt.Lifetime = 1.05f;
        Skirt.Gravity = new Vector3(0, .7f, 0);

        _brakeMaterial ??= Glow("ffb347");
        Brake = Chips(body, .06f, .06f, _brakeMaterial, 26, .3f, new Vector3(.3f, .6f, 1), 24, 4, 7, 14);
        Brake.Position = new Vector3(1.38f, 1.28f, .45f);
        Brake.OneShot = false;
        Brake.Explosiveness = 0;

        _ground = new Node3D { Name = "RammerImpact", TopLevel = true };
        rig.AddChild(_ground);
        _ringMesh ??= new TorusMesh { InnerRadius = .86f, OuterRadius = 1, Rings = 48, RingSegments = 4 };
        _ringMaterial ??= Glow("ffe9bd");
        _ring = Shape("Ring", _ringMesh, _ringMaterial);
        if (_starMaterial == null)
        {
            _starMaterial = Glow("ffd896");
            _starMaterial.NoDepthTest = true;
            _starMaterial.BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled;
            _starMaterial.BillboardKeepScale = true;
        }
        _flash = Shape("Flash", _starMesh ??= Star(), _starMaterial);
        if (_crackMaterial == null)
        {
            _crackMaterial = Glow("2b2620");
            _crackMaterial.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        }
        _cracks = Shape("Cracks", _crackMesh ??= Cracks(), _crackMaterial);

        _wave = Dust(_ground, 58, .95f, 7, 11.5f);
        _wave.Direction = Vector3.Right;
        _wave.Spread = 180;
        _wave.Flatness = 1;
        _wave.DampingMin = 11;
        _wave.DampingMax = 16;
        _wave.Lifetime = .75f;
        _wave.Gravity = new Vector3(0, .5f, 0);
        _smallDust = Dust(_ground, 46, .85f, 2.4f, 5.2f);
        _stoneMaterial ??= new StandardMaterial3D { AlbedoColor = new Color("6f675c"), Roughness = 1 };
        _rocks = Chips(_ground, .2f, .15f, _stoneMaterial, 22, .8f, Vector3.Up, 48, 7, 13, 30);
        _rocks.AngularVelocityMin = -600;
        _rocks.AngularVelocityMax = 600;
        _rocks.ParticleFlagRotateY = true;
        _rocks.ScaleAmountMin = .5f;
        _rocks.ScaleAmountMax = 1.5f;
        _sparkMaterial ??= Glow("ffc45a");
        _sparks = Chips(_ground, .09f, .09f, _sparkMaterial, 26, .42f, Vector3.Up, 70, 4, 9, 18);
    }

    // 쇠공이 맞은 자리(세계 좌표). heavy는 현장 모드 낙하, height는 바닥에서 맞은 곳까지의 높이(모델 단위).
    public void Impact(Vector3 ground, float scale, float height, bool heavy)
    {
        _ground.GlobalTransform = new Transform3D(Basis.FromScale(Vector3.One * scale), ground);
        _sparks.Position = Vector3.Up * Mathf.Max(.2f, height);
        if (heavy || height > .6f) Burst(_sparks);
        if (heavy)
        {
            _age = 0;
            _heavy = true;
            _flash.Position = Vector3.Up * Mathf.Max(.3f, height - .35f);
            _wave.Position = Vector3.Up * .26f;
            _rocks.Position = Vector3.Up * .36f;
            Burst(_wave);
            Burst(_rocks);
        }
        else
        {
            _smallDust.Position = Vector3.Up * .15f;
            Burst(_smallDust);
        }
    }

    public void Advance(float dt)
    {
        if (!_heavy) return;
        _age += dt;
        float crack = _age / CrackSeconds, ring = _age / RingSeconds, flash = _age / FlashSeconds;
        Show(_cracks, crack, .85f * (1 - Mathf.SmoothStep(.44f, 1, crack)), Vector3.One * Mathf.Min(1, .55f + _age * 5));
        float size = Mathf.Lerp(.8f, 4.1f, 1 - Mathf.Pow(Mathf.Max(0, 1 - ring), 2.4f));
        Show(_ring, ring, Mathf.Pow(Mathf.Max(0, 1 - ring), 1.2f) * .95f, new Vector3(size, .03f, size));
        Show(_flash, flash, (1 - flash * flash) * .9f, Vector3.One * Mathf.Lerp(.86f, 1.2f, 1 - (1 - flash) * (1 - flash)));
        _heavy = crack < 1;
    }

    // 죽으면 배출구를 닫고 맞은 자리 그림을 지운다. 이미 나온 증기는 제 수명대로 사라진다.
    public void Stop()
    {
        foreach (CpuParticles3D vent in new[] { Stack, SafetyValve, LeftValve, RightValve, WinchSteam, Brake }) vent.Emitting = false;
        _heavy = false;
        _ring.Visible = _flash.Visible = _cracks.Visible = false;
    }

    public static void Burst(CpuParticles3D particles)
    {
        particles.Restart();
        particles.Emitting = true;
    }

    public static CpuParticles3D Steam(Node3D parent, Vector3 at, Vector3 direction, int amount, float size, float slow, float fast)
    {
        CpuParticles3D steam = SteampunkHardware.CreateSteamPlume("Steam", at, amount, size, slow, fast);
        steam.Direction = direction.Normalized();
        steam.Spread = 14;
        steam.Lifetime = .85f;
        steam.DampingMin = 3.2f;
        steam.DampingMax = 5;
        steam.Gravity = new Vector3(.1f, 1.1f, 0);
        steam.ScaleAmountMin = .7f;
        steam.ScaleAmountMax = 1.5f;
        steam.Emitting = false;
        parent.AddChild(steam, true);
        return steam;
    }

    public static CpuParticles3D Dust(Node3D parent, int amount, float size, float slow = 1.6f, float fast = 3.2f)
    {
        if (_dustRamp == null)
        {
            _dustRamp = new Gradient();
            _dustRamp.SetColor(0, new Color("cdb88e", .6f));
            _dustRamp.SetColor(1, new Color("cdb88e", 0));
        }
        CpuParticles3D dust = SteampunkHardware.CreateSteamPlume("Dust", Vector3.Zero, amount, size, slow, fast);
        dust.ColorRamp = _dustRamp;
        dust.Direction = Vector3.Up;
        dust.Spread = 88;
        dust.Lifetime = .8f;
        dust.OneShot = true;
        dust.Explosiveness = .95f;
        dust.Gravity = new Vector3(0, -.5f, 0);
        dust.DampingMin = 2.5f;
        dust.DampingMax = 4;
        dust.Emitting = false;
        parent.AddChild(dust, true);
        return dust;
    }

    private static CpuParticles3D Chips(Node3D parent, float size, float height, Material material, int amount, float lifetime,
        Vector3 direction, float spread, float slow, float fast, float gravity)
    {
        var chips = new CpuParticles3D
        {
            Name = "Chips", Amount = amount, Lifetime = lifetime, OneShot = true, Explosiveness = 1, Emitting = false, LocalCoords = false,
            Direction = direction, Spread = spread, InitialVelocityMin = slow, InitialVelocityMax = fast,
            Gravity = new Vector3(0, -gravity, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new BoxMesh { Size = new Vector3(size, height, size), Material = material }
        };
        parent.AddChild(chips, true);
        return chips;
    }

    private MeshInstance3D Shape(string name, Mesh mesh, Material material)
    {
        var shape = new MeshInstance3D
        {
            Name = name, Mesh = mesh, MaterialOverride = material, Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _ground.AddChild(shape);
        return shape;
    }

    private static void Show(MeshInstance3D shape, float life, float alpha, Vector3 scale)
    {
        shape.Visible = life < 1;
        if (!shape.Visible) return;
        shape.Transparency = 1 - alpha;
        shape.Scale = scale;
    }

    private static StandardMaterial3D Glow(string color) => new()
    {
        AlbedoColor = new Color(color), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha
    };

    // 뾰족한 섬광.
    private static ArrayMesh Star()
    {
        static Vector3 Point(int k)
        {
            float angle = k * Mathf.Tau / 20 + .1f, reach = k % 4 == 0 ? 1 : k % 2 == 0 ? .72f : .36f;
            return new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0) * reach;
        }
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < 20; i++)
            foreach (Vector3 vertex in new[] { Vector3.Zero, Point((i + 1) % 20), Point(i) }) surface.AddVertex(vertex);
        return surface.Commit();
    }

    // 맞은 자리에서 여덟 갈래로 뻗는 금. 모든 램머가 한 모양을 나눠 쓴다.
    private static ArrayMesh Cracks()
    {
        const int steps = 5;
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        var random = new RandomNumberGenerator { Seed = 11 };
        void Branch(Vector3 at, float angle, float width, float length, int depth)
        {
            for (int i = 0; i < steps; i++)
            {
                angle += random.RandfRange(-.7f, .7f);
                Vector3 along = new(Mathf.Cos(angle), 0, Mathf.Sin(angle)), side = new(-along.Z, 0, along.X);
                Vector3 to = at + along * (length / steps);
                float near = width * (1 - i / (float)steps), far = width * (1 - (i + 1f) / steps);
                foreach (Vector3 vertex in new[] { at - side * near, to - side * far, at + side * near,
                    at + side * near, to - side * far, to + side * far }) surface.AddVertex(vertex);
                at = to;
                if (depth > 0 && i == 1) Branch(at, angle + (random.Randf() < .5f ? .8f : -.8f), width * .55f, length * .45f, depth - 1);
            }
        }
        for (int i = 0; i < 8; i++)
            Branch(Vector3.Zero, i * Mathf.Tau / 8 + random.RandfRange(-.25f, .25f), .17f, random.RandfRange(2.1f, 3), 1);
        return surface.Commit();
    }
}
