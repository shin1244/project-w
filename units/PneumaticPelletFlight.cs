using Godot;

// The pilot uses a pellet, the walker reuses its baked bar or mortar round. Both are visual cues only.
public partial class PneumaticPelletFlight : Node3D
{
    private Vector3 _start, _end, _impactDir;
    private Node3D _target;
    private MeshInstance3D _body, _glow, _blastCore, _blastRing;
    private ProjectileTrail _trail;
    private StandardMaterial3D _blastCoreMat, _blastRingMat;
    private float _age, _duration, _arc, _impactAge, _impactDuration;
    private bool _mortar, _isWalker, _landed;

    private static readonly SphereMesh PelletMesh = new() { Radius = .035f, Height = .07f, RadialSegments = 8, Rings = 4 };
    private static readonly SphereMesh GlowMesh = new() { Radius = .065f, Height = .13f, RadialSegments = 8, Rings = 4 };
    private static readonly SphereMesh BlastSphereMesh = new() { Radius = .32f, Height = .64f, RadialSegments = 10, Rings = 6 };
    private static readonly TorusMesh RingMesh = new() { InnerRadius = .32f, OuterRadius = .46f, Rings = 12, RingSegments = 6 };
    private static readonly BoxMesh SparkMesh = new() { Size = new Vector3(.055f, .055f, .24f) };
    private static readonly SphereMesh SootMesh = new() { Radius = .22f, Height = .44f, RadialSegments = 7, Rings = 4 };

    private static readonly StandardMaterial3D PelletMaterial = new()
    {
        AlbedoColor = new Color("d8d1ad"), Metallic = .7f, Roughness = .35f,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
    };
    private static readonly StandardMaterial3D GlowMaterial = new()
    {
        AlbedoColor = new Color(1f, .83f, .48f, .92f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
    };
    private static readonly StandardMaterial3D SparkMaterial = new()
    {
        AlbedoColor = new Color("ff9e44"),
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
    };
    private static readonly StandardMaterial3D SootMaterial = new()
    {
        AlbedoColor = new Color(.26f, .24f, .22f, .68f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
    };

    public void Launch(Vector3 start, Vector3 end, Node3D target, MeshInstance3D bar = null, bool mortar = false, float elevation = .86f)
    {
        TopLevel = true; _start = start; _end = end; _target = target;
        _mortar = mortar; _isWalker = bar != null;
        _duration = Mathf.Clamp(start.DistanceTo(end) / 42, .075f, .24f);
        if (mortar)
        {
            float range = (end - start).Slide(Vector3.Up).Length();
            // Leave along the rack's elevation: a close target gets a flat arc, a far one a high lob.
            _arc = Mathf.Max(.15f, (range * Mathf.Tan(elevation) + start.Y - end.Y) * .25f);
            _duration = Mathf.Clamp(range / 13f, .32f, .84f);
        }
        Vector3 flatDir = end - start;
        _impactDir = flatDir.LengthSquared() > .0001f ? flatDir.Normalized() : Vector3.Forward;
        GlobalPosition = start;
        if (start.DistanceSquaredTo(end) > .0001f)
            LookAt(end, Mathf.Abs(_impactDir.Dot(Vector3.Up)) > .98f ? Vector3.Right : Vector3.Up);
        if (mortar) Orient(0);

        _body = new MeshInstance3D
        {
            Name = bar == null ? "Pellet" : "Rebar",
            Mesh = bar?.Mesh ?? PelletMesh,
            MaterialOverride = bar == null ? PelletMaterial : null,
            Scale = bar?.GlobalBasis.Scale ?? new Vector3(1, 1, 2.4f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_body);

        if (_isWalker)
        {
            _glow = new MeshInstance3D
            {
                Name = "HotTip",
                Mesh = GlowMesh,
                MaterialOverride = GlowMaterial,
                Scale = mortar ? new Vector3(1.5f, 1.5f, 2.2f) : new Vector3(.95f, .95f, 2.4f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_glow);
        }

        _trail = new ProjectileTrail
        {
            Name = "Trail",
            Life = mortar ? .18f : _isWalker ? .075f : .05f,
            Width = mortar ? .21f : _isWalker ? .115f : .07f,
            HeadColor = mortar ? new Color(1f, .58f, .22f, .94f)
                : _isWalker ? new Color(1f, .84f, .48f, .92f)
                : new Color(.95f, .97f, 1f, .85f)
        };
        AddChild(_trail);
    }

    private void Orient(float t)
    {
        var tangent = _end - _start + Vector3.Up * (4 * _arc * (1 - 2 * t));
        if (!tangent.IsZeroApprox())
            LookAt(GlobalPosition + tangent, Mathf.Abs(tangent.Normalized().Y) > .98f ? Vector3.Right : Vector3.Up);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (_landed)
        {
            UpdateImpact(dt);
            return;
        }
        if (_target == null || !GodotObject.IsInstanceValid(_target) || !_target.IsInsideTree()
            || !_target.IsVisibleInTree() || _target.IsQueuedForDeletion() || _target is Unit { IsDying: true }
            || GetParent() is not Unit shooter || shooter.IsDying || !shooter.IsVisibleInTree())
        { QueueFree(); return; }

        _age += dt;
        float t = Mathf.Min(1, _age / _duration);
        GlobalPosition = _start.Lerp(_end, t) + Vector3.Up * (4 * _arc * t * (1 - t));
        if (_arc > 0) Orient(t);
        if (t >= 1)
        {
            if (!_isWalker) { QueueFree(); return; }
            BeginImpact();
        }
    }

    private void BeginImpact()
    {
        _landed = true;
        _impactAge = 0;
        _impactDuration = _mortar ? .34f : .18f;
        GlobalPosition = _end;
        Rotation = Vector3.Zero;
        if (_body != null) _body.Visible = false;
        if (_glow != null) _glow.Visible = false;
        if (_trail != null) _trail.Recording = false;

        Sfx.At(_mortar ? "taka-mortar-hit" : "taka-rebar-hit", _end);
        CameraShake.Kick(this, _end, _mortar ? .26f : .06f);

        _blastCoreMat = new StandardMaterial3D
        {
            AlbedoColor = _mortar ? new Color("ffd37a") : new Color("ffe4a8"),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _blastCore = new MeshInstance3D
        {
            Name = "ImpactCore",
            Mesh = BlastSphereMesh,
            MaterialOverride = _blastCoreMat,
            Scale = Vector3.One * (_mortar ? .85f : .42f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_blastCore);

        _blastRingMat = new StandardMaterial3D
        {
            AlbedoColor = _mortar ? new Color(1f, .62f, .24f, .92f) : new Color(1f, .82f, .46f, .88f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _blastRing = new MeshInstance3D
        {
            Name = "ImpactRing",
            Mesh = RingMesh,
            MaterialOverride = _blastRingMat,
            Scale = Vector3.One * (_mortar ? .65f : .35f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        if (!_mortar)
        {
            // Align the rebar impact ring perpendicular to the incoming shot.
            Vector3 up = Mathf.Abs(_impactDir.Y) > .95f ? Vector3.Right : Vector3.Up;
            _blastRing.Basis = Basis.LookingAt(-_impactDir, up) * new Basis(Vector3.Right, Mathf.Pi * .5f);
        }
        AddChild(_blastRing);

        SpawnSparks();
        if (_mortar) SpawnSoot();
    }

    private void SpawnSparks()
    {
        var sparks = new CpuParticles3D
        {
            Name = "ImpactSparks",
            OneShot = true,
            Emitting = false,
            Amount = _mortar ? 16 : 8,
            Lifetime = _mortar ? .34f : .22f,
            Explosiveness = 1,
            Direction = _mortar ? Vector3.Up : (-_impactDir + Vector3.Up * .55f).Normalized(),
            Spread = _mortar ? 75 : 58,
            InitialVelocityMin = _mortar ? 3.8f : 2.6f,
            InitialVelocityMax = _mortar ? 7.2f : 5.2f,
            Gravity = new Vector3(0, -11.5f, 0),
            ScaleAmountMin = _mortar ? .85f : .65f,
            ScaleAmountMax = _mortar ? 1.45f : 1.05f,
            ParticleFlagAlignY = true,
            Mesh = SparkMesh,
            MaterialOverride = SparkMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(sparks);
        sparks.Emitting = true;
    }

    private void SpawnSoot()
    {
        var soot = new CpuParticles3D
        {
            Name = "ImpactSoot",
            OneShot = true,
            Emitting = false,
            Amount = 6,
            Lifetime = .45f,
            Explosiveness = .95f,
            Direction = Vector3.Up,
            Spread = 55,
            InitialVelocityMin = 1.2f,
            InitialVelocityMax = 2.6f,
            Gravity = new Vector3(0, 1.4f, 0),
            ScaleAmountMin = .8f,
            ScaleAmountMax = 1.6f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = .35f,
            Mesh = SootMesh,
            MaterialOverride = SootMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(soot);
        soot.Emitting = true;
    }

    private void UpdateImpact(float dt)
    {
        _impactAge += dt;
        float t = Mathf.Clamp(_impactAge / _impactDuration, 0, 1);
        float ease = 1 - (1 - t) * (1 - t);
        if (_blastCore != null && _blastCoreMat != null)
        {
            float s = _mortar ? Mathf.Lerp(.85f, 3.6f, ease) : Mathf.Lerp(.42f, 1.45f, ease);
            _blastCore.Scale = Vector3.One * s;
            // Cool from gaslight gold -> furnace orange -> faded soot.
            _blastCoreMat.AlbedoColor = new Color(
                Mathf.Lerp(1f, .75f, t),
                Mathf.Lerp(.85f, .34f, t),
                Mathf.Lerp(.50f, .14f, t),
                Mathf.Pow(1 - t, 1.6f));
        }
        if (_blastRing != null && _blastRingMat != null)
        {
            float r = _mortar ? Mathf.Lerp(.65f, 4.4f, ease) : Mathf.Lerp(.35f, 1.85f, ease);
            _blastRing.Scale = new Vector3(r, _mortar ? .45f : .65f, r);
            _blastRingMat.AlbedoColor = new Color(1f, Mathf.Lerp(.80f, .45f, t), Mathf.Lerp(.42f, .16f, t), (1 - t) * .9f);
        }
        if (_impactAge >= _impactDuration + (_mortar ? .14f : .06f))
            QueueFree();
    }
}
