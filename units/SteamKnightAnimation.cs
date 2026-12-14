using Godot;
using System.Collections.Generic;

// The server owns the dash path, speed, target and cooldown. This rig only presents its snapshot.
public partial class SteamKnightAnimation : Node
{
    private Unit _unit;
    private Node3D _rig, _rightArm, _hammer, _body, _head, _needle, _vent;
    private readonly List<Node3D> _gears = new(), _exits = new();
    private readonly List<MeshInstance3D> _wires = new(), _anchors = new(), _idlePuffs = new(), _burstPuffs = new();
    private Node3D _cables, _steam;
    private Transform3D _boilerRest;
    private const float StrideLength = 1.48f;
    private Limb _left, _right, _support;
    private Node3D _leftHeel, _rightHeel;
    private MeshInstance3D _contacts;
    private Node3D _hammerContact;
    private bool _atRest;
    private Vector3 _leftShoulder, _rightShoulder;
    private Vector3 _rigRest, _lastPosition, _releaseOrigin;
    private Basis _releaseBasis;
    private float _stride, _walk, _swing = 1, _clock, _chargeBlend, _burstAge = 10, _winchAngle;
    private uint _seenStart;
    private bool _ready, _observedInactive, _hadActive, _hasSeenStart;

    private static readonly SphereMesh PuffMesh = new() { Radius = .5f, Height = 1, RadialSegments = 8, Rings = 4 };
    private static readonly CylinderMesh CableMesh = new() { TopRadius = .014f, BottomRadius = .014f, Height = 1, RadialSegments = 5 };
    private static readonly StandardMaterial3D SteamMaterial = new()
    {
        AlbedoColor = new Color(.88f, .91f, .88f, .68f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
    };
    private static readonly StandardMaterial3D CableMaterial = new() { AlbedoColor = new Color("667680"), Metallic = .6f, Roughness = .6f };
    private static readonly StandardMaterial3D AnchorMaterial = new() { AlbedoColor = new Color("bbc1b6"), Metallic = .7f, Roughness = .5f };

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        _rig = _unit.GetNode<Node3D>("Visual/Rig");
        _leftHeel = _rig.GetNode<Node3D>("LeftLeg/Shin/Foot/Heel");
        _rightHeel = _rig.GetNode<Node3D>("RightLeg/Shin/Foot/Heel");
        var leftArm = _rig.GetNode<Node3D>("LeftArm");
        _rightArm = _rig.GetNode<Node3D>("RightArm");
        _hammer = _rightArm.GetNode<Node3D>("Hammer");
        _left = new Limb(_rig.GetNode<Node3D>("LeftLeg"), "Shin", "Foot");
        _right = new Limb(_rig.GetNode<Node3D>("RightLeg"), "Shin", "Foot");
        _support = new Limb(leftArm, "Brace", "Claw");
        _hammerContact = _hammer.GetNode<Node3D>("Contact");
        _contacts = _unit.GetNode<MeshInstance3D>("Visual/Contacts");
        _contacts.Show();
        _contacts.Scale = _rig.Scale;
        _contacts.Position = new Vector3(0, .012f, -.55f * _rig.Scale.Z);
        _body = _rig.GetNode<Node3D>("Body");
        _head = _rig.GetNode<Node3D>("Head");
        _boilerRest = _body.Transform;
        _leftShoulder = leftArm.Position;
        _rightShoulder = _rightArm.Position;
        _needle = _body.GetNode<Node3D>("PressureGauge/Needle"); _vent = _body.GetNode<Node3D>("SteamVent");
        _rigRest = _rig.Position; _lastPosition = _unit.GlobalPosition;
        _cables = new Node3D { Name = "ChargeCables", TopLevel = true, Visible = false };
        _steam = new Node3D { Name = "ChargeSteam", TopLevel = true };
        AddChild(_cables); AddChild(_steam);
        foreach (string side in new[] { "LeftWinch", "RightWinch" })
        {
            _gears.Add(_rig.GetNode<Node3D>($"{side}/Gear"));
            _exits.Add(_rig.GetNode<Node3D>($"{side}/CableExit"));
            var wire = new MeshInstance3D { Name = side + "Wire", Mesh = CableMesh, MaterialOverride = CableMaterial };
            _cables.AddChild(wire); _wires.Add(wire);
            var anchor = new MeshInstance3D { Name = side + "Anchor",
                Mesh = new CylinderMesh { TopRadius = 0, BottomRadius = .095f, Height = .24f, RadialSegments = 5 },
                MaterialOverride = AnchorMaterial };
            _cables.AddChild(anchor); _anchors.Add(anchor);
            for (int i = 0; i < 3; i++)
            {
                var barb = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(.025f, .16f, .035f) }, MaterialOverride = CableMaterial };
                anchor.AddChild(barb);
                float a = i * Mathf.Tau / 3;
                barb.Position = new Vector3(Mathf.Cos(a) * .075f, -.07f, Mathf.Sin(a) * .075f);
                barb.Rotation = new Vector3(Mathf.Sin(a) * -.6f, 0, Mathf.Cos(a) * .6f);
            }
        }
        for (int i = 0; i < 3; i++) _idlePuffs.Add(NewPuff($"ReadySteam{i}"));
        for (int i = 0; i < 16; i++) _burstPuffs.Add(NewPuff($"ReleaseSteam{i}"));
        _unit.StateChanged += OnStateChanged;
        _unit.KnightChargeChanged += OnChargeChanged;
        ProcessPriority = 10;
        _ready = true;
        OnChargeChanged(_unit);
        Pose(0, false);
    }

    private MeshInstance3D NewPuff(string name)
    {
        var puff = new MeshInstance3D { Name = name, Mesh = PuffMesh, MaterialOverride = SteamMaterial, Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _steam.AddChild(puff);
        return puff;
    }

    public override void _Process(double delta)
    {
        if (!_ready) return;
        float dt = Mathf.Max(0, (float)delta);
        Vector3 position = _unit.GlobalPosition;
        float distance = position.DistanceTo(_lastPosition); _lastPosition = position;
        if (_unit.IsDying || !_unit.IsVisibleInTree())
        {
            ClearEffects(); _observedInactive = false; _hadActive = false; _chargeBlend = 0;
            if (_unit.IsDying) { _contacts.Hide(); SetProcess(false); }
            return;
        }
        _clock += dt; _burstAge = Mathf.Min(10, _burstAge + dt);
        bool active = _unit.KnightCharge is { } charge && charge.ActiveAt(_unit.EffectTick);
        float moving = !active && dt > 0 && distance > .00001f && distance < 1 ? 1 : 0;
        _walk = Mathf.MoveToward(_walk, moving, dt * 10);
        if (moving > 0)
            _stride = Mathf.PosMod(_stride + distance / (_rig.GlobalBasis.Z.Length() * StrideLength), 1);
        if (active && distance < 2) _winchAngle += distance / .14f;
        if (_hadActive && !active) ClearBurst();
        _hadActive = active;
        _chargeBlend = Mathf.MoveToward(_chargeBlend, active ? 1 : 0, dt * (active ? 14 : 7));
        Pose(dt, active);
        AnimateCables(active);
        AnimateSteam(active);
    }

    private float SwingPhase(float start, float end) =>
        Mathf.SmoothStep(0, 1, Mathf.Clamp((_swing - start) / (end - start), 0, 1));

    private void Pose(float dt, bool active)
    {
        _swing = Mathf.Min(1, _swing + dt / .64f);
        bool resting = _swing == 1 && _chargeBlend == 0 && _walk == 0;
        if (!resting || !_atRest)
        {
            float gait = _walk * (1 - _chargeBlend);
            float step = Mathf.Sin(_stride * Mathf.Tau) * gait;
            // Dip as weight transfers onto the extended claw, rise as it swings through.
            float dip = -.038f * gait * Mathf.Cos((_stride - .14f) * Mathf.Tau);
            _rig.Rotation = new Vector3(-.17f * _chargeBlend, 0, 0);
            _rig.Position = _rigRest + Vector3.Up * dip * _rig.Scale.Y;
            _left.Place(Stride(.33f, .16f, gait, dip), new Vector3(.82f, 0, -.06f) * _chargeBlend);
            _right.Place(Stride(.83f, .16f, gait, dip), new Vector3(.55f, 0, .06f) * _chargeBlend);
            _support.Place(Stride(0, .23f, gait, dip), Vector3.Right * (.66f * _chargeBlend));
            PoseUpperBody(step);
            if (_chargeBlend > 0)
            {
                var visual = _rig.GetParent<Node3D>();
                float floor = Mathf.Min(visual.ToLocal(_leftHeel.GlobalPosition).Y, visual.ToLocal(_rightHeel.GlobalPosition).Y);
                _rig.Position -= Vector3.Up * floor;
            }
            _contacts.SetInstanceShaderParameter("left_foot", _left.Contact(_contacts));
            _contacts.SetInstanceShaderParameter("right_foot", _right.Contact(_contacts));
            _contacts.SetInstanceShaderParameter("claw", _support.Contact(_contacts));
            _contacts.SetInstanceShaderParameter("hammer", _contacts.ToLocal(_hammerContact.GlobalPosition));
        }
        _atRest = resting;
        float pressure = 0;
        if (_unit.KnightCharge is { Enabled: true } snapshot)
            pressure = snapshot.IsReadyAt(_unit.EffectTick) ? 1 : active ? 1 - Mathf.Clamp(ChargeAge(snapshot) / .18f, 0, 1) : .22f;
        _needle.Rotation = new Vector3(0, 0, Mathf.DegToRad(Mathf.Lerp(120, -105, pressure)));
        if (active)
        {
            _gears[0].Rotation = new Vector3(-_winchAngle, 0, 0);
            _gears[1].Rotation = new Vector3(_winchAngle, 0, 0);
        }
    }

    // Travel at ground speed during stance, then lift and reach ahead for the next plant.
    private Vector3 Stride(float phase, float lift, float gait, float dip)
    {
        const float stance = .58f;
        float t = Mathf.PosMod(_stride + phase, 1);
        float air = Mathf.Max(0, (t - stance) / (1 - stance));
        float travel = t - stance / 2 - Mathf.SmoothStep(0, 1, air);
        return new Vector3(0, lift * Mathf.Pow(Mathf.Sin(air * Mathf.Pi), 2) * gait - dip,
            travel * StrideLength * gait);
    }

    // Rotate the two rigid links around their baked pivots. The bend direction
    // comes from the original knee/elbow, and the sole stays level through stance.
    private sealed class Limb(Node3D root, string jointName, string tipName)
    {
        private readonly Node3D _joint = root.GetNode<Node3D>(jointName);
        private readonly Node3D _tip = root.GetNode<Node3D>($"{jointName}/{tipName}");

        public void Place(Vector3 offset, Vector3 slide)
        {
            Vector3 upper = _joint.Position, lower = _tip.Position;
            if (offset.IsZeroApprox())
            {
                root.Rotation = slide;
                _joint.Basis = _tip.Basis = Basis.Identity;
                return;
            }
            Vector3 reach = upper + lower + offset;
            float a = upper.Length(), b = lower.Length();
            float distance = Mathf.Clamp(reach.Length(), Mathf.Abs(a - b) + .001f, a + b - .001f);
            Vector3 axis = reach.Normalized();
            float along = (a * a - b * b + distance * distance) / (2 * distance);
            Vector3 pole = upper.Slide((upper + lower).Normalized()).Slide(axis).Normalized();
            Vector3 bend = axis * along + pole * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            Basis first = new(new Quaternion(upper.Normalized(), bend.Normalized()));
            Basis second = new(new Quaternion(lower.Normalized(), (axis * distance - bend).Normalized()));
            root.Basis = Basis.FromEuler(slide) * first;
            _joint.Basis = first.Transposed() * second;
            _tip.Basis = second.Transposed();
        }

        public Vector3 Contact(Node3D plane) =>
            plane.ToLocal(_tip.GlobalPosition) - Vector3.Up * (root.Position + _joint.Position + _tip.Position).Y;
    }

    private void PoseUpperBody(float step)
    {
        // Pivot the boiler around the planted brace. The cockpit is a separate
        // breakup part, but always moves with the boiler while the unit is alive.
        float wind = 0, lift = 0, impact = 0;
        if (_swing < 1)
        {
            float weight = 1 - _chargeBlend;
            wind = SwingPhase(0, .32f) * (1 - SwingPhase(.32f, .55f)) * weight;
            lift = SwingPhase(.035f, .37f) * (1 - SwingPhase(.37f, .59f)) * weight;
            impact = SwingPhase(.32f, .56f) * (1 - SwingPhase(.65f, 1)) * weight;
        }
        var turn = Basis.FromEuler(new Vector3(0, -.12f * wind + .29f * impact + step * .064f, .09f * wind - .078f * impact - step * .025f));
        var pivot = new Transform3D(turn, _leftShoulder - turn * _leftShoulder);
        _body.Transform = pivot * _boilerRest;
        _head.Transform = _body.Transform;

        float carry = _walk * (1 - _chargeBlend);
        _rightArm.Transform = new Transform3D(turn, pivot * _rightShoulder);
        _rightArm.RotateObjectLocal(Vector3.Right,
            carry * .31f - step * .13f + .91f * lift + .48f * impact + .73f * _chargeBlend);
        _hammer.Rotation = new Vector3(.55f * lift - .38f * impact, .18f * impact, 0);
    }

    private void AnimateCables(bool active)
    {
        bool visibleTarget = Available(_unit.KnightChargeTarget);
        _cables.Visible = active && visibleTarget;
        if (!_cables.Visible || _unit.KnightCharge is not { } snapshot) return;
        Vector3 anchor = new(snapshot.Anchor.X, .13f, snapshot.Anchor.Y);
        float launch = Mathf.SmoothStep(0, 1, Mathf.Clamp(ChargeAge(snapshot) / .06f, 0, 1));
        for (int i = 0; i < _wires.Count; i++)
        {
            Vector3 start = _exits[i].GlobalPosition;
            Vector3 end = start.Lerp(anchor + new Vector3((i == 0 ? -1 : 1) * .08f, 0, 0), launch);
            Vector3 direction = end - start;
            float length = direction.Length();
            _wires[i].Visible = length > .01f;
            _anchors[i].Visible = length > .01f;
            if (length <= .01f) continue;
            Quaternion rotation = new(Vector3.Up, direction / length);
            _wires[i].GlobalPosition = (start + end) * .5f;
            _wires[i].Quaternion = rotation;
            _wires[i].Scale = new Vector3(1, length, 1);
            _anchors[i].GlobalPosition = end;
            _anchors[i].Quaternion = rotation;
        }
    }

    private void AnimateSteam(bool active)
    {
        bool ready = _unit.KnightCharge is { } snapshot && snapshot.IsReadyAt(_unit.EffectTick);
        for (int i = 0; i < _idlePuffs.Count; i++)
        {
            MeshInstance3D puff = _idlePuffs[i];
            float t = Mathf.PosMod(_clock * .75f + i / 3f, 1);
            puff.Visible = ready && t < .92f;
            if (!puff.Visible) continue;
            puff.GlobalPosition = _vent.GlobalPosition + Vector3.Up * (.07f + t * .52f)
                + _vent.GlobalBasis.Z.Normalized() * (t * .10f);
            float size = .065f + t * .19f;
            puff.Scale = new Vector3(size, size * 1.4f, size);
            puff.Transparency = Mathf.Clamp(.34f + t * .66f, 0, 1);
        }
        bool blast = active && _burstAge < .62f;
        // Late snapshots show only a small current exhaust trail, never replay the launch cloud.
        for (int i = 0; i < _burstPuffs.Count; i++)
        {
            MeshInstance3D puff = _burstPuffs[i];
            puff.Visible = active && (blast || i < 4);
            if (!puff.Visible) continue;
            float phase = i / (float)_burstPuffs.Count;
            float t = blast ? Mathf.Clamp(_burstAge / .62f, 0, 1) : Mathf.PosMod(_clock * 2 + i / 4f, 1);
            Basis basis = blast ? _releaseBasis : _vent.GlobalBasis.Orthonormalized();
            Vector3 origin = blast ? _releaseOrigin : _vent.GlobalPosition;
            float angle = i * 2.39996f;
            Vector3 spread = new(Mathf.Cos(angle) * (.15f + t * .75f), .20f + t * .8f + phase * .30f,
                .10f + t * (1.25f + phase * .90f));
            puff.GlobalPosition = origin + basis * spread;
            float size = blast ? .20f + t * .83f + phase * .20f : .10f + t * .34f;
            puff.Scale = new Vector3(size, size * 1.15f, size);
            puff.Transparency = Mathf.Clamp((blast ? .05f : .4f) + t * .88f, 0, 1);
        }
    }

    private void OnChargeChanged(Unit unit)
    {
        if (!_ready) return;
        if (unit.IsDying || !unit.IsVisibleInTree()) { ClearEffects(); _observedInactive = false; return; }
        if (unit.KnightCharge is not { } snapshot) { ClearEffects(); return; }
        bool active = snapshot.ActiveAt(unit.EffectTick);
        if (!active)
        {
            _observedInactive = true; _hadActive = false; ClearEffects();
            Pose(0, false);
            return;
        }
        bool unseen = !_hasSeenStart || snapshot.StartTick != _seenStart;
        if (unseen)
        {
            _seenStart = snapshot.StartTick; _hasSeenStart = true;
            if (_observedInactive && unit.IsVisibleInTree() && !unit.IsDying && unit.EffectTick - snapshot.StartTick <= 2)
            {
                _burstAge = 0; _releaseOrigin = _vent.GlobalPosition; _releaseBasis = _vent.GlobalBasis.Orthonormalized();
            }
            else _burstAge = 10;
        }
        _hadActive = true;
        if (unseen && unit.EffectTick > snapshot.StartTick + 2) _chargeBlend = 1;
        Pose(0, true); AnimateCables(true); AnimateSteam(true);
    }

    private void OnStateChanged(UnitState state, bool swung)
    {
        if (_ready && !_unit.IsDying && swung && state.Activity == UnitActivity.Attack
            && !(_unit.KnightCharge?.ActiveAt(_unit.EffectTick) ?? false)) _swing = 0;
    }

    private void ClearBurst() { _burstAge = 10; foreach (var puff in _burstPuffs) puff.Hide(); }
    private void ClearEffects() { _cables?.Hide(); ClearBurst(); foreach (var puff in _idlePuffs) puff.Hide(); }
    private float ChargeAge(KnightChargeSnapshot snapshot) => _unit.EffectTick <= snapshot.StartTick ? 0
        : (_unit.EffectTick - snapshot.StartTick) / (float)InterpolationClock.TickRate;
    private static bool Available(Node3D target) => target != null && GodotObject.IsInstanceValid(target)
        && target.IsInsideTree() && target.IsVisibleInTree() && !target.IsQueuedForDeletion() && target is not Unit { IsDying: true };

    public override void _ExitTree()
    {
        if (!_ready || !GodotObject.IsInstanceValid(_unit)) return;
        ClearEffects();
        _unit.StateChanged -= OnStateChanged; _unit.KnightChargeChanged -= OnChargeChanged;
    }
}
