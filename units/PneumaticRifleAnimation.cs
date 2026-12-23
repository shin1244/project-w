using Godot;
using System.Collections.Generic;

// Barracks rifle presentation only. STATE triggers shots; STATS supplies the reload cadence.
// The ranged lane gear deliberately keeps NailerAnimation and its bow.
public partial class PneumaticRifleAnimation : Node
{
    private Unit _unit;
    private Node3D _rig, _rifle, _muzzle, _leftGrip, _rightGrip, _button, _tankExit, _gunInlet, _hose;
    private Node3D _leftLeg, _rightLeg, _airBurst, _shotTarget, _carryGrip;
    // Out of combat the rail walker carries the rail across its front, breech on the right and the
    // barrel to the left, the left hand on the barrel (user sketch 2026-12-14). Aiming swings it forward.
    private static readonly Vector3 CarryPivot = new(.98f, 1.2f, -.72f);
    private static readonly Vector3 CarryLeftHand = new(0, .2f, -1.5f);
    private Arm _leftArm, _rightArm;
    // The bounty hunter uses the original human rig and pressure valve.
    private WalkerPose _walker;

    private MachineWeight _weight;
    private readonly List<Node3D> _hoseSegments = new();
    private readonly List<MeshInstance3D> _puffs = new();
    private readonly List<MeshInstance3D> _sparks = new();
    private MeshInstance3D _flashCore, _flashRing;
    private StandardMaterial3D _flashMat, _ringMat, _sparkMat;
    private Transform3D _rifleRest;
    private Vector3 _rigRest, _lastPosition;
    private float _stride, _walk, _aim, _shotAge = 10, _reloadDuration = .7f;
    private bool _ready;

    private static readonly SphereMesh PuffMesh = new() { Radius = .5f, Height = 1, RadialSegments = 8, Rings = 4 };
    private static readonly CylinderMesh FlashConeMesh = new() { TopRadius = .01f, BottomRadius = .24f, Height = 1, RadialSegments = 8, Rings = 1 };
    private static readonly TorusMesh FlashRingMesh = new() { InnerRadius = .22f, OuterRadius = .32f, Rings = 12, RingSegments = 6 };
    private static readonly BoxMesh MuzzleSparkMesh = new() { Size = new Vector3(.032f, .032f, .34f) };
    private static readonly StandardMaterial3D AirMaterial = new()
    {
        AlbedoColor = new Color(.86f, .89f, .84f, .52f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
    };

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        _rig = _unit.GetNode<Node3D>("Visual/Rig");
        _rifle = _rig.GetNode<Node3D>("Rifle");
        _muzzle = _rifle.GetNode<Node3D>("Muzzle");
        _leftGrip = _rifle.GetNode<Node3D>("LeftGrip");
        _rightGrip = _rifle.GetNode<Node3D>("RightGrip");
        if (_unit.UnitType == UnitCatalog.Nailer)
        {
            _walker = new WalkerPose(_rig, _rifle);
            _carryGrip = new Marker3D { Name = "CarryGrip", Position = CarryLeftHand };
            _rifle.AddChild(_carryGrip);
        }
        else _button = _rig.GetNode<Node3D>("Body/PumpButton");
        _tankExit = _rig.GetNode<Node3D>("Body/HoseTankExit");
        _gunInlet = _rifle.GetNode<Node3D>("HoseGunInlet");
        _hose = _rig.GetNode<Node3D>("Hose");
        foreach (Node child in _hose.GetChildren()) if (child is Node3D segment) _hoseSegments.Add(segment);
        _leftArm = new Arm(_rig.GetNode<Node3D>("LeftArm"), -1);
        _rightArm = new Arm(_rig.GetNode<Node3D>("RightArm"), 1);
        _leftLeg = _rig.GetNode<Node3D>("LeftLeg");
        _rightLeg = _rig.GetNode<Node3D>("RightLeg");
        _rifleRest = _rifle.Transform; _rigRest = _rig.Position; _lastPosition = _unit.GlobalPosition;
        _airBurst = new Node3D { Name = "PneumaticAirBurst", TopLevel = true, Visible = false };
        AddChild(_airBurst);
        for (int i = 0; i < 6; i++)
        {
            var puff = new MeshInstance3D { Name = $"Air{i}", Mesh = PuffMesh, MaterialOverride = AirMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _airBurst.AddChild(puff); _puffs.Add(puff);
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
        _airBurst.AddChild(_flashCore);
        _ringMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, .76f, .36f, .88f),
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
        _airBurst.AddChild(_flashRing);
        _sparkMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, .64f, .24f, .95f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        for (int i = 0; i < 6; i++)
        {
            var spark = new MeshInstance3D
            {
                Name = $"Spark{i}",
                Mesh = MuzzleSparkMesh,
                MaterialOverride = _sparkMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _airBurst.AddChild(spark);
            _sparks.Add(spark);
        }
        ProcessPriority = 10;
        _unit.StateChanged += OnStateChanged;
        _ready = true;
        Pose();
    }

    public override void _Process(double delta)
    {
        if (!_ready) return;
        if (_unit.IsDying) { _walker?.StopSteam(); _walker?.Shadow.Hide(); ClearShot(); SetProcess(false); return; }
        float dt = Mathf.Max(0, (float)delta);
        Vector3 position = _unit.GlobalPosition;
        float distance = position.DistanceTo(_lastPosition);
        _lastPosition = position;
        if (!_unit.IsVisibleInTree()) { _walker?.SetSteamEmitting(false); ClearShot(); return; }
        float moving = dt > 0 && distance > .00001f && distance < 1
            ? (_walker != null ? 1 : Mathf.Clamp(distance / dt / 4, 0, 1)) : 0;
        _walk = Mathf.MoveToward(_walk, moving, dt * 8);
        if (distance < 1)
            _stride = Mathf.PosMod(_stride + distance * (_walker == null ? 5.5f :
                Mathf.Tau / (WalkerPose.Stride * _rig.GlobalBasis.Z.Length())), Mathf.Tau);
        _shotAge = Mathf.Min(10, _shotAge + dt);
        Node3D target = VisibleTarget();
        if (_shotTarget != null && !Available(_shotTarget)) ClearShot();
        _aim = Mathf.MoveToward(_aim, _unit.State.Activity == UnitActivity.Attack && target != null ? 1 : 0, dt * 6);
        // The stance follows the server's site mode (SIEGE_STATE); the client never deploys on its own.
        float deploy = _unit.Siege?.DeploymentAt(_unit.RenderTick) ?? 0;
        float reach = _unit.Stats is { Range: > 0 } stats ? stats.Range : 7;
        _walker?.Track(dt, deploy, target != null ? AimPoint(target) : null, reach);
        _walker?.TickSteampunk(dt, _walk, _shotAge, _reloadDuration);
        Pose();
        AnimateAirBurst();
    }

    private void Pose()
    {
        float recoilDur = Mathf.Min(_walker?.MortarShot == true ? .34f : .26f, _reloadDuration * .42f);
        float recoil = PunchRecoil(_shotAge, recoilDur);
        if (_walker == null)
        {
            float step = Mathf.Sin(_stride) * .36f * _walk;
            _leftLeg.Rotation = new Vector3(step, 0, 0);
            _rightLeg.Rotation = new Vector3(-step, 0, 0);
            _rig.Position = _rigRest + Vector3.Up * (Mathf.Abs(Mathf.Sin(_stride)) * .025f * _walk);
        }
        else
        {
            _walker.Place(_stride, _walk, recoil, _shotAge / _reloadDuration);
            if (_walker.Landed is { } foot)
            {
                _weight ??= _unit.GetNodeOrNull<MachineWeight>("MachineWeight");
                if (_weight != null) { _weight.FootfallDriven = true; _weight.Stomp(foot); }
            }
        }
        float carry = _walker == null ? 0 : Mathf.Max(Ease(1 - _aim), _walker.Lean);
        _rifle.Position = _rifleRest.Origin.Lerp(CarryPivot, carry) + Vector3.Back * (recoil * (_walker == null ? .085f : _walker.MortarShot ? 0 : .22f))
            + Vector3.Down * (_walker?.Settle ?? 0) + new Vector3(.11f,-.36f,-.72f) * (_walker?.Lean ?? 0);
        Quaternion rest = _rifleRest.Basis.GetRotationQuaternion() * new Quaternion(Vector3.Up, Mathf.Pi / 2 * carry)
            * new Quaternion(Vector3.Right, (_walker == null ? -.12f : -.035f) * (1 - _aim));
        _rifle.Quaternion = rest;
        Node3D target = VisibleTarget();
        if (target != null && _aim > 0)
        {
            Vector3 point = AimPoint(target);
            Vector3 direction = point - _rifle.GlobalPosition;
            if (direction.LengthSquared() > .001f && Mathf.Abs(direction.Normalized().Dot(Vector3.Up)) < .98f)
            {
                _rifle.LookAt(point, Vector3.Up);
                // Muzzle offset is not necessarily on the rifle pivot's centreline.
                Vector3 offset = _muzzle.GlobalPosition - _rifle.GlobalPosition;
                Vector3 forward = -_rifle.GlobalBasis.Z.Normalized();
                Vector3 perpendicularOffset = offset - forward * offset.Dot(forward);
                _rifle.LookAt(point - perpendicularOffset, Vector3.Up);
                // The unit turns toward its target. Keep the heavy rail within the
                // arm span during turns and when a target passes under the muzzle.
                if (_walker != null)
                    _rifle.Rotation = new Vector3(Mathf.Clamp(_rifle.Rotation.X, -.23f, .24f),
                        Mathf.Clamp(_rifle.Rotation.Y, -.21f, .21f), 0);
                _rifle.Quaternion = rest.Slerp(_rifle.Quaternion, _aim * (1 - carry));
            }
        }
        _rifle.Quaternion *= new Quaternion(Vector3.Right, _walker?.MortarShot == true ? 0 : recoil * .075f);

        float p = Mathf.Clamp(_shotAge / _reloadDuration, 0, 1);
        if (_walker != null)
        {
            // The left hand leaves the barrel to brace the cab. The right follows recoil.
            var gripPoint = _rig.ToLocal(_leftGrip.GlobalPosition.Lerp(_carryGrip.GlobalPosition, carry));
            _leftArm.Reach(_walker.Brace(gripPoint), _walker.Cab);
            _rightArm.Reach(_rig.ToLocal(_rightGrip.GlobalPosition), _walker.Cab);
            PoseHose();
            return;
        }
        float reach = p < .45f ? Ease((p - .14f) / .31f) : 1 - Ease((p - .60f) / .35f);
        Vector3 grip = _rig.ToLocal(_leftGrip.GlobalPosition);
        Vector3 button = _rig.ToLocal(_button.GlobalPosition);
        float press = p > .45f && p < .60f ? Mathf.Sin((p - .45f) / .15f * Mathf.Pi) * .035f : 0;
        // An outward arc lets the support hand pass beside the shoulder instead of through the chest.
        Vector3 hand = grip.Lerp(button + Vector3.Down * press, reach)
            + new Vector3(-.24f, .23f, .08f) * Mathf.Sin(reach * Mathf.Pi);
        _leftArm.Reach(hand);
        _rightArm.Reach(_rig.ToLocal(_rightGrip.GlobalPosition));
        PoseHose();
    }

    private void PoseHose()
    {
        Vector3 start = _hose.ToLocal(_tankExit.GlobalPosition), end = _hose.ToLocal(_gunInlet.GlobalPosition);
        float outside = Mathf.Max(start.X, end.X) + .34f;
        Vector3 control1 = new(outside, start.Y - .04f, start.Z + .12f);
        Vector3 control2 = new(outside + .06f, end.Y - .28f, end.Z + .14f);
        Vector3 previous = start;
        for (int i = 0; i < _hoseSegments.Count; i++)
        {
            float t = (i + 1f) / _hoseSegments.Count, u = 1 - t;
            Vector3 next = start * (u*u*u) + control1 * (3*u*u*t) + control2 * (3*u*t*t) + end * (t*t*t);
            Vector3 direction = next - previous;
            Node3D segment = _hoseSegments[i];
            segment.Position = (previous + next) * .5f;
            segment.Quaternion = new Quaternion(Vector3.Up, direction.Normalized());
            segment.Scale = new Vector3(1, direction.Length(), 1);
            previous = next;
        }
    }

    private void OnStateChanged(UnitState state, bool swung)
    {
        if (!_ready || _unit.IsDying) return;
        if (state.Activity != UnitActivity.Attack || state.FocusId == 0)
        {
            ClearShot(); Pose(); return;
        }
        Node3D target = VisibleTarget();
        if (!swung || target == null || !_unit.IsVisibleInTree()) return;
        // Finish well inside the authoritative interval; unknown STATS uses only a cosmetic fallback.
        _reloadDuration = _unit.Stats is { Interval: > 0 } stats ? Mathf.Min(stats.Interval * .52f, .82f) : .7f;
        _walker?.SelectWeapon();
        bool mortar = _walker?.MortarShot == true;
        var muzzle = mortar ? _walker.Mouth : _muzzle;
        _shotAge = 10; _aim = 1; Pose();
        Vector3 start = muzzle.GlobalPosition, end = AimPoint(target);
        var pellet = new PneumaticPelletFlight();
        _unit.AddChild(pellet);
        pellet.Launch(start, end, target, mortar ? _walker.Round : _walker?.Bar, mortar, _walker?.Elevation ?? 0);
        _shotAge = 0; _shotTarget = target;
        _airBurst.GlobalTransform = new Transform3D(muzzle.GlobalBasis.Orthonormalized(), start);
        _airBurst.Show();
        Pose(); AnimateAirBurst();
    }

    private void AnimateAirBurst()
    {
        const float life = .24f;
        if (_shotAge >= life || !Available(_shotTarget)) { _airBurst.Hide(); return; }
        bool mortar = _walker?.MortarShot == true;
        float t = _shotAge / life;
        float scaleBoost = mortar ? 1.85f : _walker != null ? 1.15f : .75f;

        // 1. Muzzle flash core (0..90ms): hot gaslight gold -> furnace orange spike.
        float ft = Mathf.Clamp(_shotAge / (mortar ? .11f : .08f), 0, 1);
        _flashCore.Visible = ft < 1;
        if (_flashCore.Visible)
        {
            float punch = Mathf.Sin(Mathf.Pow(ft, .45f) * Mathf.Pi);
            float w = (.32f + .38f * punch) * scaleBoost;
            float len = (.55f + .75f * punch) * scaleBoost;
            _flashCore.Position = new Vector3(0, 0, -(.08f + len * .42f));
            _flashCore.Scale = new Vector3(w, len, w);
            _flashMat.AlbedoColor = new Color(1f, Mathf.Lerp(.90f, .52f, ft), Mathf.Lerp(.62f, .20f, ft), (1 - ft) * .96f);
        }

        // 2. Expanding pressure ring blasting forward out of the muzzle.
        float rt = Mathf.Clamp(_shotAge / (mortar ? .19f : .14f), 0, 1);
        _flashRing.Visible = rt < 1;
        if (_flashRing.Visible)
        {
            float ease = 1 - (1 - rt) * (1 - rt);
            float r = (.25f + 1.55f * ease) * scaleBoost;
            _flashRing.Position = new Vector3(0, 0, -(.06f + ease * .65f * scaleBoost));
            _flashRing.Scale = new Vector3(r, .55f * scaleBoost, r);
            _ringMat.AlbedoColor = new Color(1f, Mathf.Lerp(.82f, .48f, rt), Mathf.Lerp(.46f, .18f, rt), (1 - rt) * .88f);
        }

        // 3. Directional furnace-orange spark streaks spraying out in a cone.
        float st = Mathf.Clamp(_shotAge / (mortar ? .20f : .16f), 0, 1);
        _sparkMat.AlbedoColor = new Color(1f, Mathf.Lerp(.76f, .42f, st), Mathf.Lerp(.34f, .12f, st), (1 - st) * .95f);
        for (int i = 0; i < _sparks.Count; i++)
        {
            MeshInstance3D spark = _sparks[i];
            spark.Visible = st < 1 && _walker != null;
            if (!spark.Visible) continue;
            float angle = i * (Mathf.Tau / _sparks.Count) + .35f;
            float spread = (mortar ? .52f : .34f) * (.75f + (i % 3) * .22f);
            float dist = (.14f + st * (mortar ? 1.85f : 1.25f)) * (.82f + (i % 2) * .28f);
            Vector3 dir = new Vector3(Mathf.Cos(angle) * spread, Mathf.Sin(angle) * spread, -1).Normalized();
            spark.Position = dir * dist;
            spark.LookAt(_airBurst.ToGlobal(spark.Position + dir), Vector3.Up);
            float sLen = (1.1f - .65f * st) * (mortar ? 1.45f : 1f);
            spark.Scale = new Vector3(1, 1, sLen);
        }

        // 4. Compressed air & dual accumulator steam puffs.
        for (int i = 0; i < _puffs.Count; i++)
        {
            MeshInstance3D puff = _puffs[i];
            float offset = i / 5f;
            if (mortar && i >= 2)
            {
                // Vent forcefully from both accumulator flanges while the first two puffs follow the mortar round.
                int side = i % 2 == 0 ? -1 : 1;
                int tier = (i - 2) / 2;
                Vector3 chamber = _airBurst.ToLocal(_walker.Chamber);
                puff.Position = chamber + new Vector3(side * (.36f + (.58f + tier * .25f) * t), (.22f + tier * .16f) * t, .10f * t);
                puff.Scale = new Vector3(1.75f, 1.05f, 1.05f) * (.085f + (.28f + tier * .06f) * t);
            }
            else
            {
                puff.Position = new Vector3(Mathf.Sin(i * 2.1f) * t * .12f * scaleBoost, t * .06f * scaleBoost,
                    -(.05f + t * .62f * scaleBoost + offset * .15f));
                float size = (.045f + t * .19f + offset * .02f) * scaleBoost;
                puff.Scale = new Vector3(size, size, size * (1.85f - t));
            }
            puff.Transparency = Mathf.Clamp(t * .92f + offset * .08f, 0, 1);
        }
    }

    // Fast punchy kickback (~16% of duration) followed by a damped spring return with a tiny settle bounce.
    // Returns 0 at age <= 0 (keeps frame-0 muzzle alignment exact) and 0 at age >= duration.
    private static float PunchRecoil(float age, float duration)
    {
        if (age <= 0 || duration <= 0 || age >= duration) return 0;
        float u = age / duration;
        const float peak = .16f;
        if (u < peak)
        {
            float k = u / peak;
            return 1 - (1 - k) * (1 - k) * (1 - k);
        }
        float r = (u - peak) / (1 - peak);
        float smoothEnd = 1 - r * r;
        return Mathf.Exp(-3.4f * r) * Mathf.Cos(r * Mathf.Pi * 1.15f) * smoothEnd;
    }

    private void ClearShot() { _shotAge = 10; _shotTarget = null; _airBurst?.Hide(); }
    private Node3D VisibleTarget() => Available(_unit.ActionTarget) ? _unit.ActionTarget : null;
    private static bool Available(Node3D target) => target != null && GodotObject.IsInstanceValid(target)
        && target.IsInsideTree() && target.IsVisibleInTree() && !target.IsQueuedForDeletion() && target is not Unit { IsDying: true };
    private static Vector3 AimPoint(Node3D target) => target.GlobalPosition
        + Vector3.Up * (target is Unit unit ? unit.HealthBarHeight * .48f : 1.2f);
    private static float Ease(float t) => Mathf.SmoothStep(0, 1, Mathf.Clamp(t, 0, 1));

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(_unit)) _unit.StateChanged -= OnStateChanged;
    }

    // Heavy gait (2026-12-16): long strides keep the footfall rate down at the server's speed, the
    // cab drops onto each planted foot and recovers slowly, sways over the stance leg, and the rail
    // settles a beat later. The rig only presents motion; position and speed are the server's.
    private sealed class WalkerPose
    {
        internal const float Stride = 2.4f;
        private const float Lift = .21f, Drop = .1f, Sway = .05f;
        private readonly WalkerLimb _left, _right, _rearLeft, _rearRight;
        private readonly Node3D _rig, _leftWheel, _rightWheel, _body, _head, _leftFoot, _rightFoot;
        private readonly Transform3D _bodyRest, _headRest;
        private readonly Vector3 _rigRest, _pivot;
        private bool _planted;
        private readonly Node3D _base, _pins, _frontL, _frontR;
        private readonly Vector3 _hipL, _hipR;
        private readonly Node3D _rearL, _rearR, _ring;
        private readonly Vector3 _backL, _backR;
        private float _deploy, _baseYaw, _counter;

        private const float RearRise = .15f;
        public float Lean => Ease((_deploy - .12f) / .88f);

        public Vector3 Brace(Vector3 grip)
        {
            float t = Ease((_deploy - .04f) / .4f);
            var ground = new Vector3(-.84f, .133f, -2.02f - RearRise*.56f*Lean);
            return grip.Lerp(ground,t) + Vector3.Left * (.5f * Mathf.Sin(t*Mathf.Pi));
        }

        // The legs stay planted; the rack alone turns toward the target and sets its own elevation.
        private const float TurretSpeed = 2.6f, ElevationSpeed = 1.4f;
        private const float LowElevation = .2f, HighElevation = 1.0f;
        private float _rackYaw;
        public float Elevation { get; private set; } = HighElevation;

        public void Track(float dt, float deploy, Vector3? aim, float reach)
        {
            float yaw = _rig.GetParent<Node3D>().GlobalRotation.Y;
            if (_deploy == 0) _baseYaw = yaw;
            _deploy = Mathf.Clamp(deploy, 0, 1);
            if (_deploy == 0) _baseYaw = Mathf.RotateToward(_baseYaw, yaw, dt * 12);
            _counter = _deploy == 0 ? 0 : Mathf.AngleDifference(yaw, _baseYaw);
            float wantYaw = -_counter, wantElevation = HighElevation;
            if (aim is Vector3 point && _deploy > 0)
            {
                Vector3 from = _rack.GlobalPosition, flat = (point - from).Slide(Vector3.Up);
                if (flat.LengthSquared() > .01f)
                {
                    wantYaw = Mathf.AngleDifference(_baseYaw, Mathf.Atan2(-flat.X, -flat.Z));
                    // Close targets get a flat, direct shot; the rack climbs to a high lob near full reach.
                    float k = Mathf.Clamp(flat.Length() / Mathf.Max(reach, 1), 0, 1);
                    wantElevation = Mathf.Lerp(LowElevation, HighElevation, Ease(k));
                }
            }
            if (_deploy == 0) { _rackYaw = 0; Elevation = HighElevation; }
            else
            {
                _rackYaw = Mathf.RotateToward(_rackYaw, wantYaw, dt * TurretSpeed);
                Elevation = Mathf.MoveToward(Elevation, wantElevation, dt * ElevationSpeed);
            }
        }

        private readonly Node3D _rack, _mast;
        private readonly Vector3 _mount;
        private readonly Basis _stowed;
        private readonly Vector3 _rackScale;
        public readonly Node3D Mouth;
        public readonly MeshInstance3D Round;
        public Vector3 Chamber => _rack.ToGlobal(Vector3.Forward * .31f);
        public bool MortarShot { get; private set; }

        public void SelectWeapon() => MortarShot = Lean >= .85f;

        private void AimRack(float recoil)
        {
            // Clear the boiler before pivoting the entire bundle over the cab.
            Vector3 root = Cab * _mount;
            var lift = new Vector3(-.055f,.57f,-.075f) * Lean;
            _mast.Visible = lift.LengthSquared() > .0001f;
            if (_mast.Visible)
                _mast.Transform = new Transform3D(new Basis(new Quaternion(Vector3.Up,lift.Normalized()))
                    .ScaledLocal(new Vector3(1,lift.Length(),1)),root);
            var direction = new Basis(Vector3.Up,_rackYaw) * new Basis(Vector3.Right,Elevation);
            var aim = (Cab.Basis * _stowed).Slerp(direction,Ease((_deploy-.3f)/.7f));
            _rack.Basis = aim.ScaledLocal(_rackScale);
            _rack.Position = root + lift + aim.Z * (MortarShot ? recoil * .22f : 0);
        }

        // Fold each front shin forward into a level runner, leaving the sole flat.
        private static void Kneel(Node3D leg, Node3D foot, float side, float t)
        {
            if (t == 0) return;
            var knee = foot.GetParent<Node3D>();
            var thigh = new Quaternion(knee.Position.Normalized(), new Vector3(side*.64f,-.205f,0).Normalized());
            var shin = new Quaternion(foot.Position.Normalized(),new Vector3(0,-.05f,-.55f).Normalized());
            var a = Quaternion.Identity.Slerp(thigh,t);
            var b = Quaternion.Identity.Slerp(shin,t);
            leg.Basis = new Basis(a);
            knee.Quaternion = a.Inverse()*b;
            foot.Quaternion = b.Inverse();
            // Compensate the curved knee path so the ankle stays on the floor.
            var pos = leg.Position + leg.Basis * knee.Position + b*foot.Position;
            leg.Position += Vector3.Up * (.16f - pos.Y);
        }
        private float _lastFall, _gearSpin, _governorSpin, _wheelSpin;
        private readonly Node3D _gearL, _gearR, _governor;
        private readonly CpuParticles3D _boilerSteam;
        private readonly Vector3 _loaded;
        private readonly float _scale;
        public readonly MeshInstance3D Bar;
        public readonly MeshInstance3D Shadow;
        // Rail lag below its carried pose, and the planted foot on the frame a footfall lands.
        public Transform3D Cab { get; private set; }
        public float Settle { get; private set; }
        public Vector3? Landed { get; private set; }

        public WalkerPose(Node3D rig, Node3D rail)
        {
            _rig = rig;
            _rigRest = rig.Position;
            _base = rig.GetNode<Node3D>("Undercarriage");
            _pins = rig.GetNode<Node3D>("Stakes");
            _frontL = rig.GetNode<Node3D>("LeftLeg");
            _frontR = rig.GetNode<Node3D>("RightLeg");
            _hipL = _frontL.Position;
            _hipR = _frontR.Position;
            _rearL = rig.GetNode<Node3D>("RearLeftLeg");
            _rearR = rig.GetNode<Node3D>("RearRightLeg");
            _ring = rig.GetNode<Node3D>("Turntable");
            _backL = _rearL.Position;
            _backR = _rearR.Position;
            _rearLeft = new WalkerLimb(rig.GetNode<Node3D>("RearLeftLeg"), "Shin", "Foot");
            _rearRight = new WalkerLimb(rig.GetNode<Node3D>("RearRightLeg"), "Shin", "Foot");
            _scale = rig.Scale.Y;
            _left = new WalkerLimb(rig.GetNode<Node3D>("LeftLeg"), "Shin", "Foot");
            _right = new WalkerLimb(rig.GetNode<Node3D>("RightLeg"), "Shin", "Foot");
            _leftFoot = rig.GetNode<Node3D>("LeftLeg/Shin/Foot");
            _rightFoot = rig.GetNode<Node3D>("RightLeg/Shin/Foot");
            _body = rig.GetNode<Node3D>("Body");
            _head = rig.GetNode<Node3D>("Head");
            _bodyRest = _body.Transform; _headRest = _head.Transform;
            _pivot = (rig.GetNode<Node3D>("LeftLeg").Position + rig.GetNode<Node3D>("RearRightLeg").Position) * .5f;
            _leftWheel = rail.GetNode<Node3D>("LeftWheel");
            _rightWheel = rail.GetNode<Node3D>("RightWheel");
            Bar = rail.GetNode<MeshInstance3D>("Rebar/Mesh");
            _loaded = Bar.Position;
            _rack = rig.GetNode<Node3D>("Mortar");
            _mast = rig.GetNode<Node3D>("MortarLift");
            _mount = _rack.Position;
            _rackScale = _rack.Scale;
            _stowed = _rack.Basis.Orthonormalized();
            Mouth = _rack.GetNode<Node3D>("Muzzle");
            Round = _rack.GetNode<MeshInstance3D>("Round/Mesh");
            Shadow = rig.GetParent().GetNode<MeshInstance3D>("Contacts");
            Shadow.Scale = rig.Scale;
            Shadow.Show();

            // Exposed Tier 1 external-combustion brass turbines, Watt steam governor, and stack plume.
            _gearL = SteampunkHardware.CreateSpokedGear("BoilerGearL", .26f, .075f, 12, 4, axisX: true);
            _gearL.Position = new Vector3(-.975f, .835f, .008f);
            _body.AddChild(_gearL);
            _gearR = SteampunkHardware.CreateSpokedGear("BoilerGearR", .26f, .075f, 12, 4, axisX: true);
            _gearR.Position = new Vector3(.975f, .835f, .008f);
            _body.AddChild(_gearR);
            _governor = SteampunkHardware.CreateSteamGovernor("BoilerGovernor", .64f);
            _governor.Position = new Vector3(0, 1.19f, .14f);
            _body.AddChild(_governor);
            Node3D exhaust = _body.GetNodeOrNull<Node3D>("Exhaust");
            Vector3 stackOrigin = exhaust?.Position ?? new Vector3(.238f, 1.47f, .18f);
            _boilerSteam = SteampunkHardware.CreateSteamPlume("BoilerSteam", stackOrigin, 12, .36f, .7f, 1.25f);
            _body.AddChild(_boilerSteam);
        }

        public void SetSteamEmitting(bool emitting) => _boilerSteam.Emitting = emitting;
        public void StopSteam() => _boilerSteam.Emitting = false;

        public void TickSteampunk(float dt, float walk, float shotAge, float reloadDuration)
        {
            float progress = Mathf.Clamp(shotAge / Mathf.Max(.01f, reloadDuration), 0, 1);
            float shotBurst = progress < 1 ? (1 - progress) * (1 - progress) : 0f;
            float load = walk * 2.6f + _deploy * 1.4f + shotBurst * 4.5f;
            _gearSpin = Mathf.PosMod(_gearSpin + dt * (1.4f + load), Mathf.Tau);
            _governorSpin = Mathf.PosMod(_governorSpin + dt * (4.4f + load * 1.8f), Mathf.Tau);
            _gearL.Rotation = new Vector3(_gearSpin, 0, 0);
            _gearR.Rotation = new Vector3(_gearSpin, 0, 0);
            _governor.Rotation = new Vector3(0, _governorSpin, 0);

            // Continuous pressurized flywheel idle hum + explosive burst spin on every rebar shot.
            float wheelRate = 2.1f + walk * 1.4f + (!MortarShot ? shotBurst * 38f : 0f);
            _wheelSpin = Mathf.PosMod(_wheelSpin + dt * wheelRate, Mathf.Tau);
            _leftWheel.Rotation = Vector3.Up * _wheelSpin;
            _rightWheel.Rotation = Vector3.Down * _wheelSpin;

            _boilerSteam.Emitting = true;
            _boilerSteam.SpeedScale = 1f + .35f * walk + .4f * _deploy + .85f * shotBurst;
        }

        // 0 just after a foot lands, 1 at the bottom of the drop, back to 0 as the cab rises.
        private static float Impact(float fall)
        {
            fall = Mathf.PosMod(fall, 1);
            return fall < .12f ? Ease(fall / .12f) : 1 - Ease((fall - .12f) / .6f);
        }

        public void Place(float stride, float walk, float recoil, float progress)
        {
            Landed = null;
            bool resting = walk == 0 && progress >= 1 && _deploy == 0;
            if (resting && _planted) return;
            _planted = resting;
            // A foot lands at stride 0 (left) and pi (right).
            float fall = stride / Mathf.Pi;
            float impact = Impact(fall) * walk;
            float brace = Ease((_deploy-.18f)/.82f);
            float dip = -.085f * recoil * (1-brace) - Drop * impact;
            _rig.Rotation = Vector3.Up * _counter;
            float rise = RearRise * _backL.Y * Lean;
            var pitch = new Basis(Vector3.Right,-Mathf.Asin(Mathf.Sin(.293f*Lean) + rise / (_backL.Z-_hipL.Z)));
            var axle = (_backL + _backR)*.5f;
            var slope = new Transform3D(pitch, axle - pitch*axle + Vector3.Up*rise);
            _base.Transform = slope;
            _pins.Position = Vector3.Down * (.30f * Ease(_deploy/.36f));
            _frontL.Position = slope * _hipL;
            _frontR.Position = slope * _hipR;
            _rearL.Position = _backL + Vector3.Up*rise;
            _rearR.Position = _backR + Vector3.Up*rise;
            _ring.Transform = slope;
            _rig.Position = _rigRest + Vector3.Up * (dip * _scale);
            // Diagonal pairs keep the rail supported through both halves of the stride.
            var first = Step(stride, walk, dip);
            var second = Step(Mathf.PosMod(stride + Mathf.Pi, Mathf.Tau), walk, dip);
            Vector3 extension = new(0,-rise,rise*.85f);
            _left.Place(first, Vector3.Zero);
            _rearRight.Place(first + extension, Vector3.Zero);
            _right.Place(second, Vector3.Zero);
            _rearLeft.Place(second + extension, Vector3.Zero);
            Kneel(_frontL,_leftFoot,-1,Lean);
            Kneel(_frontR,_rightFoot,1,Lean);
            Shadow.SetInstanceShaderParameter("left_foot", _left.Contact(Shadow));
            Shadow.SetInstanceShaderParameter("right_foot", _right.Contact(Shadow));
            Shadow.SetInstanceShaderParameter("claw", _rearLeft.Contact(Shadow));
            Shadow.SetInstanceShaderParameter("hammer", _rearRight.Contact(Shadow));
            float landed = Mathf.PosMod(fall, 1);
            if (walk > .5f && landed < _lastFall)
                Landed = (Mathf.PosMod(fall, 2) < 1 ? _leftFoot : _rightFoot).GlobalPosition;
            _lastFall = landed;

            // The cab rolls over the stance leg, nods onto each footfall, and absorbs firing recoil.
            float cabRecoilPitch = MortarShot ? -.052f * recoil : .058f * recoil * (1 - brace);
            Vector3 cabRecoilDrop = MortarShot ? Vector3.Down * (.045f * recoil) : Vector3.Zero;
            var turn = Basis.FromEuler(new Vector3(-.03f * impact - (.63f + RearRise*.8f) * Lean + cabRecoilPitch, 0, Sway * Mathf.Sin(stride + .35f) * walk));
            var pivot = new Transform3D(turn, slope * _pivot - turn * _pivot + cabRecoilDrop);
            Cab = pivot;
            AimRack(recoil);
            _body.Transform = pivot * _bodyRest;
            _head.Transform = pivot * _headRest;
            Settle = Drop * .6f * Impact(fall - .09f) * walk;

            float t = Mathf.Min(progress, 1);
            Round.Visible = !MortarShot || t >= .32f;
            Round.Position = Vector3.Back * (MortarShot ? .61f * (1-Ease((t-.32f)/.62f)) : 0);
            Bar.Visible = MortarShot || t >= .32f;
            Bar.Position = MortarShot ? _loaded : _loaded + Vector3.Back * (.72f * (1 - Ease((t - .32f) / .62f)));
        }

        // Stance carries the foot back at ground speed; the swing lifts it high, carries it
        // forward and sets it down late so the plant reads as a stamp.
        private static Vector3 Step(float phase, float walk, float dip)
        {
            float t = phase / Mathf.Tau;
            float lift = Mathf.Max(0, (t - .56f) / .44f);
            float rise = Mathf.Sin(Mathf.Pow(lift, .8f) * Mathf.Pi);
            return new Vector3(0, rise * Lift * walk - dip, (t - .28f - Ease(lift)) * Stride * walk);
        }
    }

    private sealed class Arm
    {
        private readonly Node3D _shoulder, _elbow, _hand, _slide;
        private readonly Vector3 _socket;
        private readonly float _upperLength, _lowerLength, _side;
        public Arm(Node3D shoulder, float side)
        {
            _socket = shoulder.Position; _shoulder = shoulder; _side = side; _elbow = shoulder.GetNode<Node3D>("Elbow");
            _upperLength = _elbow.Position.Length();
            _hand = _elbow.GetNode<Node3D>("Hand");
            _lowerLength = _hand.Position.Length();
            _slide = _elbow.GetNodeOrNull<Node3D>("Slide");
        }
        public void Reach(Vector3 target, Transform3D? cab = null)
        {
            if (cab.HasValue) _shoulder.Position = cab.Value * _socket;
            Vector3 delta = target - _shoulder.Position;
            float length = _lowerLength;
            if (_slide != null)
            {
                float extension = Mathf.Max(0, delta.Length() + .07f - _upperLength - length);
                length += extension;
                _slide.Visible = extension > .001f;
                _slide.Scale = new Vector3(1, Mathf.Max(.001f, extension), 1);
                _hand.Position = Vector3.Down * length;
            }
            float distance = Mathf.Clamp(delta.Length(), .02f, (_upperLength + length) * .999f);
            Vector3 direction = delta.Normalized();
            Vector3 pole = new(_side * .8f, -.8f, .16f);
            pole = (pole - direction * pole.Dot(direction)).Normalized();
            float along = (_upperLength*_upperLength - length*length + distance*distance) / (2*distance);
            float height = Mathf.Sqrt(Mathf.Max(0, _upperLength*_upperLength - along*along));
            Vector3 bend = direction * along + pole * height;
            Quaternion upper = new(Vector3.Down, bend.Normalized());
            Quaternion lower = new(Vector3.Down, (direction * distance - bend).Normalized());
            _shoulder.Quaternion = upper;
            _elbow.Quaternion = upper.Inverse() * lower;
            if (_slide != null) _hand.Quaternion = lower.Inverse();
        }
    }
}
