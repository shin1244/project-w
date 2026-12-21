using Godot;
using System.Collections.Generic;

// Presentation only: all attack and siege timing comes from authoritative snapshots.
// The steam pourCannon's walk, aim, muzzle flash and shells. The flame automaton that shared it was removed (2026-12-21).
public partial class WorkshopMachineVisual : Node3D
{
    private Unit _unit;
    private Node3D _rig, _muzzle;
    private PourCannonPose _pourCannonPose;
    private PourCannonPressureSteam _pressureSteam;
    private Vector3 _previousPosition;
    private readonly List<MeshInstance3D> _fire = new();
    private readonly List<MeshInstance3D> _sparks = new();
    private readonly List<MeshInstance3D> _smoke = new();
    private MeshInstance3D _flashCore, _flashRing;
    private StandardMaterial3D _flashMat, _ringMat, _sparkMat, _smokeMat;
    private Node3D _fireRoot, _shotTarget;
    private float _clock, _walk, _gait, _shotAge = 10;
    private bool _ready, _siegeShot;

    private static readonly SphereMesh PuffMesh = new() { Radius = .5f, Height = 1, RadialSegments = 8, Rings = 4 };
    private static readonly CylinderMesh FlashConeMesh = new() { TopRadius = .01f, BottomRadius = .34f, Height = 1, RadialSegments = 10, Rings = 1 };
    private static readonly TorusMesh FlashRingMesh = new() { InnerRadius = .28f, OuterRadius = .40f, Rings = 14, RingSegments = 6 };
    private static readonly BoxMesh SparkMesh = new() { Size = new Vector3(.042f, .042f, .42f) };

    private static StandardMaterial3D FireMaterial(string color) => new()
    {
        AlbedoColor = new Color(color), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        EmissionEnabled = true, Emission = new Color(color), EmissionEnergyMultiplier = 1.3f
    };
    private static readonly StandardMaterial3D Orange = FireMaterial("f77b28");
    private static readonly StandardMaterial3D Yellow = FireMaterial("ffdf74");

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        _rig = _unit.GetNode<Node3D>("Visual/Rig");
        _pourCannonPose = new PourCannonPose(_rig);
        _pressureSteam = new PourCannonPressureSteam(this, _rig.GetNode<Node3D>("Hull/MainTurret/ChimneyVents"));
        _muzzle = _pourCannonPose.MobileMuzzle;
        ApplyPourCannonPose(0);
        _previousPosition = _unit.GlobalPosition;

        _fireRoot = new Node3D { Name = "MuzzleFire", Visible = false, TopLevel = true };
        AddChild(_fireRoot);
        for (int i = 0; i < 3; i++)
        {
            var flame = new MeshInstance3D { Mesh = PuffMesh, MaterialOverride = i % 2 == 0 ? Orange : Yellow,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _fireRoot.AddChild(flame); _fire.Add(flame);
        }
        _flashMat = new StandardMaterial3D
        {
            AlbedoColor = new Color("ffd37a"),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _flashCore = new MeshInstance3D
        {
            Name = "FlashCore",
            Mesh = FlashConeMesh,
            MaterialOverride = _flashMat,
            Rotation = new Vector3(-Mathf.Pi * .5f, 0, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _fireRoot.AddChild(_flashCore);

        _ringMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, .70f, .30f, .90f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _flashRing = new MeshInstance3D
        {
            Name = "FlashRing",
            Mesh = FlashRingMesh,
            MaterialOverride = _ringMat,
            Rotation = new Vector3(Mathf.Pi * .5f, 0, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _fireRoot.AddChild(_flashRing);

        _sparkMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, .64f, .24f, .95f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        for (int i = 0; i < 8; i++)
        {
            var spark = new MeshInstance3D
            {
                Name = $"Spark{i}",
                Mesh = SparkMesh,
                MaterialOverride = _sparkMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _fireRoot.AddChild(spark);
            _sparks.Add(spark);
        }

        _smokeMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(.78f, .79f, .75f, .58f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        for (int i = 0; i < 6; i++)
        {
            var puff = new MeshInstance3D
            {
                Name = $"Smoke{i}",
                Mesh = PuffMesh,
                MaterialOverride = _smokeMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _fireRoot.AddChild(puff);
            _smoke.Add(puff);
        }

        _unit.StateChanged += OnStateChanged;
        _unit.SiegeChanged += OnSiegeChanged;
        ProcessPriority = 10;
        _ready = true;
    }

    public override void _Process(double delta)
    {
        if (_unit.IsDying) { ClearEffects(); SetProcess(false); return; }
        float dt = (float)delta;
        _clock += dt; _shotAge += dt;
        Vector3 position = _unit.GlobalPosition;
        float distance = position.DistanceTo(_previousPosition);
        _previousPosition = position;
        float move = distance < 1 && dt > 0 ? distance / dt : 0;
        _walk = Mathf.Lerp(_walk, Mathf.Clamp(move / 2f, 0, 1), Mathf.Min(1, dt * 10));
        if (distance < 1 && _unit.Siege?.Mode is null or SiegeMode.Mobile) _gait = Mathf.PosMod(_gait + distance / (_pourCannonPose.StanceTravelPerRadian * _rig.GlobalBasis.Z.Length()), Mathf.Tau);
        ApplyPourCannonPose(dt);
        _pressureSteam.Update(_unit);
        UpdateFire();
    }

    // Fast punchy kickback followed by damped spring return; 0 at age <= 0 keeps frame-0 muzzle alignment exact.
    private float Recoil
    {
        get
        {
            const float dur = .28f, peak = .15f;
            if (_shotAge <= 0 || _shotAge >= dur) return 0;
            float u = _shotAge / dur;
            if (u < peak) { float k = u / peak; return 1 - (1 - k) * (1 - k) * (1 - k); }
            float r = (u - peak) / (1 - peak);
            return Mathf.Exp(-3.5f * r) * Mathf.Cos(r * Mathf.Pi * 1.1f) * (1 - r * r);
        }
    }

    private const float SiegeKick = .055f, SiegeHold = .15f, SiegeRunOut = .85f;

    // The siege tube slams back hard, holds, then the trunnion gears run it back out (0 = in battery, 1 = fully back).
    private float SiegeTravel
    {
        get
        {
            if (!_siegeShot || _shotAge <= 0) return 0;
            if (_shotAge < SiegeKick) { float t = _shotAge / SiegeKick; return 1 - (1 - t) * (1 - t) * (1 - t); }
            return 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp((_shotAge - SiegeKick - SiegeHold) / SiegeRunOut, 0, 1));
        }
    }

    private void ApplyPourCannonPose(float dt)
    {
        Node3D target = _unit.ActionTarget;
        bool mobileAttacking = _unit.State.Activity == UnitActivity.Attack && _unit.Siege?.Mode is null or SiegeMode.Mobile;
        _pourCannonPose.Apply(_unit.Siege?.DeploymentAt(_unit.EffectTick) ?? 0, _gait, Recoil, _siegeShot, SiegeTravel, dt,
            _unit.State.FocusId == 0 && _walk > .1f, mobileAttacking, VisibleTarget(target) ? target.GlobalPosition : null);
    }

    private static bool VisibleTarget(Node3D target) => target != null && GodotObject.IsInstanceValid(target)
        && target.IsInsideTree() && !target.IsQueuedForDeletion() && target.IsVisibleInTree()
        && (target is not Unit unit || !unit.IsDying);

    private void OnStateChanged(UnitState state, bool swung)
    {
        if (!_unit.IsDying) ApplyPourCannonPose(0);
        if (!swung || state.Activity != UnitActivity.Attack || _unit.IsDying) return;
        // A late attack message must not fire a weapon while its carriage is folding or unfolding.
        if (_unit.Siege is { Transitioning: true }) { ClearShot(); return; }
        Node3D target = _unit.ActionTarget;
        if (!VisibleTarget(target)) { ClearShot(); return; }
        _shotTarget = target; _shotAge = 0;
        _siegeShot = _unit.Siege?.Mode == SiegeMode.Deployed;
        ApplyPourCannonPose(0); // STATE already turned Aim; launch from this mode's current muzzle immediately.
        _muzzle = _siegeShot ? _pourCannonPose.SiegeMuzzle : _pourCannonPose.MobileMuzzle;
        var shell = new WorkshopShellFlight { Name = "WorkshopShell", Siege = _siegeShot, Shake = _siegeShot ? .38f : .10f };
        _unit.AddChild(shell);
        shell.Launch(_muzzle.GlobalPosition, TargetCenter(target), target);
        UpdateFire();
    }

    private static Vector3 TargetCenter(Node3D target) => target.GlobalPosition + Vector3.Up *
        (target is Unit unit ? unit.HealthBarHeight * .42f : 1.1f);

    private void UpdateFire()
    {
        float duration = _siegeShot ? .36f : .20f;
        if (_shotAge >= duration || !VisibleTarget(_shotTarget) || !_unit.IsVisibleInTree()) { ClearShot(); return; }
        Vector3 end = TargetCenter(_shotTarget), start = _muzzle.GlobalPosition;
        Vector3 direction = end - start;
        if (direction.LengthSquared() < .01f) { ClearShot(); return; }
        _fireRoot.Visible = true;
        _fireRoot.GlobalPosition = start;
        if (_siegeShot)
            _fireRoot.GlobalBasis = _muzzle.GlobalBasis.Orthonormalized();
        else
            _fireRoot.LookAt(end, Mathf.Abs(direction.Normalized().Dot(Vector3.Up)) > .99f ? Vector3.Right : Vector3.Up);

        float scaleBoost = _siegeShot ? 2.15f : .95f;

        // 1. Inner flame plume (0..140ms mobile / 0..200ms siege)
        float flameDur = _siegeShot ? .20f : .13f;
        float ft = Mathf.Clamp(_shotAge / flameDur, 0, 1);
        float strength = ft < 1 ? Mathf.Sin(Mathf.Pi * Mathf.Clamp(ft, .05f, .99f)) : 0;
        float length = _siegeShot ? 1.55f : .58f;
        for (int i = 0; i < _fire.Count; i++)
        {
            _fire[i].Visible = ft < 1;
            if (!_fire[i].Visible) continue;
            float fraction = (i + .5f) / _fire.Count;
            float width = (.14f + fraction * .22f) * (.55f + strength * .45f) * (_siegeShot ? 1.75f : 1.05f);
            _fire[i].Position = new Vector3(Mathf.Sin(_clock * 55 + i * 2) * .03f, Mathf.Sin(i * 3 + _clock * 40) * .03f, -length * fraction);
            _fire[i].Scale = new Vector3(width, width, length / _fire.Count * 2.4f);
        }

        // 2. Directional gaslight-to-furnace blast cone
        float ct = Mathf.Clamp(_shotAge / (_siegeShot ? .15f : .09f), 0, 1);
        _flashCore.Visible = ct < 1;
        if (_flashCore.Visible)
        {
            float punch = Mathf.Sin(Mathf.Pow(ct, .45f) * Mathf.Pi);
            float w = (.36f + .44f * punch) * scaleBoost;
            float len = (.68f + .88f * punch) * scaleBoost;
            _flashCore.Position = new Vector3(0, 0, -(.08f + len * .45f));
            _flashCore.Scale = new Vector3(w, len, w);
            _flashMat.AlbedoColor = new Color(1f, Mathf.Lerp(.90f, .48f, ct), Mathf.Lerp(.60f, .18f, ct), (1 - ct) * .96f);
        }

        // 3. Expanding muzzle pressure ring
        float rt = Mathf.Clamp(_shotAge / (_siegeShot ? .24f : .15f), 0, 1);
        _flashRing.Visible = rt < 1;
        if (_flashRing.Visible)
        {
            float ease = 1 - (1 - rt) * (1 - rt);
            float r = (.32f + 1.85f * ease) * scaleBoost;
            _flashRing.Position = new Vector3(0, 0, -(.08f + ease * .85f * scaleBoost));
            _flashRing.Scale = new Vector3(r, .55f * scaleBoost, r);
            _ringMat.AlbedoColor = new Color(1f, Mathf.Lerp(.82f, .44f, rt), Mathf.Lerp(.42f, .16f, rt), (1 - rt) * .90f);
        }

        // 4. Fiery muzzle sparks spraying forward
        float st = Mathf.Clamp(_shotAge / (_siegeShot ? .26f : .16f), 0, 1);
        _sparkMat.AlbedoColor = new Color(1f, Mathf.Lerp(.78f, .40f, st), Mathf.Lerp(.34f, .12f, st), (1 - st) * .95f);
        for (int i = 0; i < _sparks.Count; i++)
        {
            MeshInstance3D spark = _sparks[i];
            spark.Visible = st < 1;
            if (!spark.Visible) continue;
            float angle = i * (Mathf.Tau / _sparks.Count) + .25f;
            float spread = (_siegeShot ? .58f : .38f) * (.72f + (i % 3) * .24f);
            float dist = (.16f + st * (_siegeShot ? 2.45f : 1.35f)) * (.80f + (i % 2) * .28f);
            Vector3 dir = new Vector3(Mathf.Cos(angle) * spread, Mathf.Sin(angle) * spread, -1).Normalized();
            spark.Position = dir * dist;
            spark.LookAt(_fireRoot.ToGlobal(spark.Position + dir), Vector3.Up);
            spark.Scale = new Vector3(1, 1, (1.15f - .65f * st) * (_siegeShot ? 1.55f : .95f));
        }

        // 5. Billowing warm steam & cannon smoke puffs
        float smt = _shotAge / duration;
        _smokeMat.AlbedoColor = new Color(.78f, .78f, .74f, (1 - smt) * (_siegeShot ? .64f : .48f));
        for (int i = 0; i < _smoke.Count; i++)
        {
            MeshInstance3D puff = _smoke[i];
            float ang = i * (Mathf.Tau / _smoke.Count) + .4f;
            float rad = (.12f + smt * (_siegeShot ? 1.05f : .48f)) * (.75f + (i % 2) * .35f);
            float fwd = .16f + smt * (_siegeShot ? 1.95f : .95f) + (i / 6f) * .35f;
            puff.Position = new Vector3(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad + smt * .32f, -fwd);
            float size = (.14f + smt * .46f) * (_siegeShot ? 1.45f : .72f);
            puff.Scale = Vector3.One * size;
        }
    }

    private void OnSiegeChanged(Unit unit)
    {
        ClearShot();
        if (!unit.IsDying) ApplyPourCannonPose(0);
        _pressureSteam.Update(unit);
    }
    private void ClearShot() { _shotTarget = null; if (_fireRoot != null) _fireRoot.Visible = false; }
    private void ClearEffects()
    {
        ClearShot(); _pressureSteam?.Clear();
    }
    public override void _ExitTree()
    {
        if (!_ready || !GodotObject.IsInstanceValid(_unit)) return;
        _unit.StateChanged -= OnStateChanged; _unit.SiegeChanged -= OnSiegeChanged;
    }
}
