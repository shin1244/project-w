using Godot;

// Presentation of HEALING: a stream from the healer's device (BeamOrigin) or deployed crane hook
// (CraneBeamOrigin) to its patient's chest.
//  - Mobile Mode: crisp alchemical teal welding stream + contact welding sparks.
//  - Site Mode: thickened dual-layer teal/gaslight-gold crane tether + pulsing buff halo ring + rising buff motes.
// Plays a single lock-on SFX when acquiring a new patient or switching into deployed crane tether.
public partial class HealingBeam : Node3D
{
    private Unit _unit;
    private Node3D _origin, _craneOrigin;
    private MeshInstance3D _stream, _buffAura, _sourceFlare, _contactHalo, _buffRing;
    private StandardMaterial3D _streamMat, _buffAuraMat, _flareMat, _haloMat, _ringMat;
    private CpuParticles3D _weldSparks, _buffMotes;
    private readonly MeshInstance3D[] _drops = new MeshInstance3D[6];
    private float _clock;
    private uint _lastPatientId;
    private bool _lastDeployed;

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        _origin = _unit.FindChild("BeamOrigin", true, false) as Node3D;
        _craneOrigin = _unit.FindChild("CraneBeamOrigin", true, false) as Node3D;
        TopLevel = true;

        Color teal = new("5fe3d0");
        Color gold = new("ffd37a");

        _streamMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(teal, .58f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _stream = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = .034f, BottomRadius = .034f, Height = 1, RadialSegments = 8 },
            MaterialOverride = _streamMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_stream);

        // Outer gaslight-gold energy sheath shown only during Site Mode crane buff tether.
        _buffAuraMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(gold, .34f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _buffAura = new MeshInstance3D
        {
            Name = "CraneBuffAura",
            Mesh = new CylinderMesh { TopRadius = .072f, BottomRadius = .072f, Height = 1, RadialSegments = 8 },
            MaterialOverride = _buffAuraMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_buffAura);

        var dropMat = new StandardMaterial3D
        {
            AlbedoColor = new Color("c9fff6"), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true, Emission = teal
        };
        for (int i = 0; i < _drops.Length; i++)
        {
            _drops[i] = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = .058f, Height = .116f, RadialSegments = 6, Rings = 3 },
                MaterialOverride = dropMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_drops[i]);
        }

        // Source flare at torch tip / crane hook.
        _flareMat = new StandardMaterial3D
        {
            AlbedoColor = new Color("b8fff4"), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _sourceFlare = new MeshInstance3D
        {
            Name = "SourceFlare",
            Mesh = new SphereMesh { Radius = .11f, Height = .22f, RadialSegments = 8, Rings = 4 },
            MaterialOverride = _flareMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_sourceFlare);

        // Contact weld glow on the patient's torso.
        _haloMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(teal, .55f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _contactHalo = new MeshInstance3D
        {
            Name = "ContactHalo",
            Mesh = new SphereMesh { Radius = .18f, Height = .36f, RadialSegments = 8, Rings = 4 },
            MaterialOverride = _haloMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_contactHalo);

        // Horizontal golden-teal buff ring around the tethered ally in Site Mode (signals ATK + Armor buff).
        _ringMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(gold, .78f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _buffRing = new MeshInstance3D
        {
            Name = "SiteBuffRing",
            Mesh = new TorusMesh { InnerRadius = .52f, OuterRadius = .62f, Rings = 18, RingSegments = 6 },
            MaterialOverride = _ringMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_buffRing);

        // Welding sparks at contact point.
        _weldSparks = new CpuParticles3D
        {
            Name = "WeldSparks",
            Emitting = false,
            Amount = 10,
            Lifetime = .24f,
            Direction = Vector3.Up,
            Spread = 75,
            InitialVelocityMin = 1.6f,
            InitialVelocityMax = 3.4f,
            Gravity = new Vector3(0, -9.5f, 0),
            ScaleAmountMin = .65f,
            ScaleAmountMax = 1.1f,
            ParticleFlagAlignY = true,
            Mesh = new BoxMesh { Size = new Vector3(.028f, .028f, .16f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("ffd37a"), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_weldSparks);

        // Rising golden-teal motes around the Site-Mode buffed ally.
        _buffMotes = new CpuParticles3D
        {
            Name = "BuffMotes",
            Emitting = false,
            Amount = 12,
            Lifetime = .65f,
            Direction = Vector3.Up,
            Spread = 22,
            InitialVelocityMin = 1.1f,
            InitialVelocityMax = 2.0f,
            Gravity = new Vector3(0, .5f, 0),
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Ring,
            EmissionRingRadius = .65f,
            EmissionRingInnerRadius = .45f,
            EmissionRingHeight = .2f,
            Mesh = new SphereMesh { Radius = .055f, Height = .11f, RadialSegments = 6, Rings = 3 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("7ff2df"), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_buffMotes);

        Visible = false;
    }

    public override void _Process(double delta)
    {
        _clock += (float)delta;
        bool deployed = _unit.Siege?.Mode == SiegeMode.Deployed && _craneOrigin != null;
        Node3D source = deployed ? _craneOrigin : _origin;
        Node3D patient = _unit.IsDying || source == null ? null : _unit.HealingTarget;
        if (patient == null)
        {
            Visible = false;
            _weldSparks.Emitting = false;
            _buffMotes.Emitting = false;
            _lastPatientId = 0;
            _lastDeployed = false;
            return;
        }

        Vector3 from = source.GlobalPosition;
        float chest = patient is Unit unit ? unit.HealthBarHeight * .45f : 1;
        Vector3 to = patient.GlobalPosition + Vector3.Up * chest;
        Vector3 along = to - from;
        float length = along.Length();
        if (length < .05f)
        {
            Visible = false;
            _weldSparks.Emitting = false;
            _buffMotes.Emitting = false;
            return;
        }

        Visible = true;
        uint pid = _unit.HealingTargetId;
        if (_unit.UnitType == UnitCatalog.Medic && _unit.IsVisibleInTree() && (pid != _lastPatientId || deployed != _lastDeployed))
        {
            Sfx.At(deployed ? "ash-crane-tether" : "ash-weld", from);
            _lastPatientId = pid;
            _lastDeployed = deployed;
        }

        float pulse = 1 + .14f * Mathf.Sin(_clock * (deployed ? 7.5f : 12f));
        Vector3 up = along / length;
        var align = new Basis(new Quaternion(Vector3.Up, up));
        Vector3 mid = (from + to) * .5f;

        float widthScale = deployed ? 1.45f * pulse : pulse;
        _stream.GlobalTransform = new Transform3D(align * Basis.FromScale(new Vector3(widthScale, length, widthScale)), mid);
        _buffAura.Visible = deployed;
        if (deployed)
        {
            float auraW = 1 + .18f * Mathf.Sin(_clock * 6f + 1.1f);
            _buffAura.GlobalTransform = new Transform3D(align * Basis.FromScale(new Vector3(auraW, length, auraW)), mid);
        }

        float speed = deployed ? 1.55f : 1.1f;
        for (int i = 0; i < _drops.Length; i++)
        {
            float t = Mathf.PosMod(_clock * speed + i / (float)_drops.Length, 1);
            _drops[i].GlobalPosition = from + along * t;
            _drops[i].Scale = Vector3.One * (deployed ? 1.35f : 1f);
        }

        _sourceFlare.GlobalPosition = from;
        _sourceFlare.Scale = Vector3.One * ((deployed ? 1.55f : .95f) * pulse);
        _contactHalo.GlobalPosition = to;
        _contactHalo.Scale = Vector3.One * ((deployed ? 1.45f : 1f) * pulse);

        _weldSparks.GlobalPosition = to;
        _weldSparks.Emitting = _unit.IsVisibleInTree();

        _buffRing.Visible = deployed;
        _buffMotes.Emitting = deployed && _unit.IsVisibleInTree();
        if (deployed)
        {
            float ringPulse = 1 + .08f * Mathf.Sin(_clock * 5.2f);
            _buffRing.GlobalPosition = patient.GlobalPosition + Vector3.Up * .18f;
            _buffRing.Scale = new Vector3(ringPulse, 1, ringPulse);
            _buffRing.Rotation = new Vector3(0, _clock * 1.4f, 0);
            _buffMotes.GlobalPosition = patient.GlobalPosition + Vector3.Up * .35f;
        }
    }
}
