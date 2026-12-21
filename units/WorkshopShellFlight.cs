using Godot;

// A short cosmetic arc to a visible snapshot position; it never follows hidden units or deals damage.
public partial class WorkshopShellFlight : Node3D
{
    private Vector3 _start, _end;
    private Node3D _target;
    private float _elapsed, _duration, _arc;
    private MeshInstance3D _projectile, _outerRing, _innerRing;
    private bool _landed;
    // How hard the camera jolts where the shell lands (CameraShake); deployed siege shots hit harder.
    public float Shake { get; set; }
    // Deployed siege shells fly heavier, leave a thicker furnace trail, and trigger a full AoE concrete blast.
    public bool Siege { get; set; }

    private StandardMaterial3D _material, _outerRingMat, _innerRingMat;
    private ProjectileTrail _trail;

    private static readonly TorusMesh RingMesh = new() { InnerRadius = .36f, OuterRadius = .48f, Rings = 16, RingSegments = 6 };
    private static readonly BoxMesh SparkMesh = new() { Size = new Vector3(.07f, .07f, .30f) };
    private static readonly BoxMesh RubbleMesh = new() { Size = new Vector3(.16f, .12f, .18f) };
    private static readonly SphereMesh SootMesh = new() { Radius = .30f, Height = .60f, RadialSegments = 8, Rings = 4 };
    private static readonly StandardMaterial3D SparkMaterial = new()
    {
        AlbedoColor = new Color("ff9e44"),
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
    };
    private static readonly StandardMaterial3D RubbleMaterial = new()
    {
        AlbedoColor = new Color("6b675f"),
        Roughness = .92f
    };
    private static readonly StandardMaterial3D SootMaterial = new()
    {
        AlbedoColor = new Color(.22f, .20f, .18f, .74f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
    };

    public void Launch(Vector3 start, Vector3 end, Node3D target)
    {
        TopLevel = true; _start = start; _end = end; _target = target;
        float distance = start.DistanceTo(end);
        _duration = Siege ? Mathf.Clamp(distance / 22f, .28f, .64f) : Mathf.Clamp(distance / 28f, .16f, .44f);
        _arc = Siege ? Mathf.Clamp(distance * .20f, 1.4f, 3.6f) : Mathf.Min(1.6f, distance * .11f);
        GlobalPosition = start;
        _material = new StandardMaterial3D
        {
            AlbedoColor = Siege ? new Color("ffd37a") : new Color("ffdc8a"),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        float radius = Siege ? .165f : .105f;
        _projectile = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = radius, Height = radius * 2, RadialSegments = 10, Rings = 5 },
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_projectile);
        AddChild(_trail = new ProjectileTrail
        {
            Name = "Trail",
            Life = Siege ? .22f : .12f,
            Width = Siege ? .28f : .16f,
            HeadColor = Siege ? new Color(1f, .62f, .24f, .95f) : new Color(1f, .78f, .4f, .9f)
        });
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (!_landed && (_target == null || !GodotObject.IsInstanceValid(_target) || !_target.IsInsideTree() ||
            !_target.IsVisibleInTree() || _target.IsQueuedForDeletion() || _target is Unit { IsDying: true } ||
            GetParent() is Unit { IsDying: true }))
        { QueueFree(); return; }

        _elapsed += dt;
        float t = Mathf.Min(1, _elapsed / _duration);
        if (!_landed)
            GlobalPosition = _start.Lerp(_end, t) + Vector3.Up * (4 * _arc * t * (1 - t));
        if (t >= 1)
        {
            if (!_landed) BeginImpact();
            float impactLife = Siege ? .48f : .22f;
            float impact = (_elapsed - _duration) / impactLife;
            if (impact >= 1) { QueueFree(); return; }
            float ease = 1 - (1 - impact) * (1 - impact);
            float domeScale = Siege ? (1 + ease * 11.5f) : (1 + ease * 5.8f);
            _projectile.Scale = Vector3.One * domeScale;
            _material.AlbedoColor = new Color(
                Mathf.Lerp(1f, .35f, impact),
                Mathf.Lerp(.84f, .24f, impact),
                Mathf.Lerp(.46f, .14f, impact),
                Mathf.Pow(1 - impact, 1.45f));
            if (_outerRing != null && _outerRingMat != null)
            {
                float r = Siege ? Mathf.Lerp(.7f, 6.4f, ease) : Mathf.Lerp(.4f, 2.4f, ease);
                _outerRing.Scale = new Vector3(r, .45f, r);
                _outerRingMat.AlbedoColor = new Color(1f, Mathf.Lerp(.76f, .38f, impact), Mathf.Lerp(.36f, .12f, impact), (1 - impact) * .92f);
            }
            if (_innerRing != null && _innerRingMat != null)
            {
                float it = Mathf.Clamp(impact * 1.45f, 0, 1);
                float ie = 1 - (1 - it) * (1 - it);
                float r = Mathf.Lerp(.5f, 4.2f, ie);
                _innerRing.Scale = new Vector3(r, .6f, r);
                _innerRingMat.AlbedoColor = new Color(1f, .90f, .58f, (1 - it) * .9f);
            }
        }
    }

    private void BeginImpact()
    {
        _landed = true;
        GlobalPosition = _end;
        _trail.Recording = false;
        Sfx.At(Siege ? "artillery-siege-hit" : "artillery-mobile-hit", _end);
        if (Shake > 0) CameraShake.Kick(this, _end, Shake);

        _outerRingMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, .64f, .24f, .92f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _outerRing = new MeshInstance3D
        {
            Name = "ShockRing",
            Mesh = RingMesh,
            MaterialOverride = _outerRingMat,
            Position = new Vector3(0, -Mathf.Min(_end.Y, .85f) + .08f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_outerRing);

        if (Siege)
        {
            _innerRingMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, .88f, .56f, .9f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            };
            _innerRing = new MeshInstance3D
            {
                Name = "InnerShockRing",
                Mesh = RingMesh,
                MaterialOverride = _innerRingMat,
                Position = new Vector3(0, -Mathf.Min(_end.Y, .85f) + .12f, 0),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_innerRing);
        }

        // Furnace sparks burst
        var sparks = new CpuParticles3D
        {
            Name = "BlastSparks",
            OneShot = true,
            Emitting = false,
            Amount = Siege ? 22 : 10,
            Lifetime = Siege ? .44f : .26f,
            Explosiveness = 1,
            Direction = Vector3.Up,
            Spread = 78,
            InitialVelocityMin = Siege ? 4.8f : 2.8f,
            InitialVelocityMax = Siege ? 9.5f : 5.4f,
            Gravity = new Vector3(0, -13f, 0),
            ScaleAmountMin = Siege ? .9f : .65f,
            ScaleAmountMax = Siege ? 1.55f : 1.05f,
            ParticleFlagAlignY = true,
            Mesh = SparkMesh,
            MaterialOverride = SparkMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(sparks);
        sparks.Emitting = true;

        // Concrete rubble & billowing soot column for deployed siege shells
        if (Siege)
        {
            var rubble = new CpuParticles3D
            {
                Name = "ConcreteRubble",
                OneShot = true,
                Emitting = false,
                Amount = 10,
                Lifetime = .55f,
                Explosiveness = 1,
                Direction = Vector3.Up,
                Spread = 65,
                InitialVelocityMin = 3.2f,
                InitialVelocityMax = 6.8f,
                Gravity = new Vector3(0, -15f, 0),
                ScaleAmountMin = .75f,
                ScaleAmountMax = 1.4f,
                Mesh = RubbleMesh,
                MaterialOverride = RubbleMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(rubble);
            rubble.Emitting = true;

            var soot = new CpuParticles3D
            {
                Name = "BlastSoot",
                OneShot = true,
                Emitting = false,
                Amount = 8,
                Lifetime = .60f,
                Explosiveness = .95f,
                Direction = Vector3.Up,
                Spread = 52,
                InitialVelocityMin = 1.8f,
                InitialVelocityMax = 3.8f,
                Gravity = new Vector3(0, 1.5f, 0),
                ScaleAmountMin = 1.0f,
                ScaleAmountMax = 2.2f,
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
                EmissionSphereRadius = .65f,
                Mesh = SootMesh,
                MaterialOverride = SootMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(soot);
            soot.Emitting = true;
        }
    }
}
