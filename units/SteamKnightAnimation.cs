using Godot;

// Walk and hammer swing of the rammer rig, driven by the unit's position and server STATE.
public partial class SteamKnightAnimation : Node
{
    private Unit _unit;
    private Node3D _rig, _rightArm, _hammer, _body, _head;
    private Transform3D _boilerRest;
    // Long enough that the footfall rate reads as a heavy machine at the server speed (2026-12-16).
    internal const float StrideLength = 1.9f;
    private WalkerLimb _left, _right, _support;
    private MeshInstance3D _contacts;
    private Node3D _hammerContact;
    private bool _atRest;
    private Vector3 _leftShoulder, _rightShoulder;
    private Vector3 _rigRest, _lastPosition;
    private float _stride, _walk, _swing = 1;
    private bool _ready;

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        _rig = _unit.GetNode<Node3D>("Visual/Rig");
        var leftArm = _rig.GetNode<Node3D>("LeftArm");
        _rightArm = _rig.GetNode<Node3D>("RightArm");
        _hammer = _rightArm.GetNode<Node3D>("Hammer");
        _left = new WalkerLimb(_rig.GetNode<Node3D>("LeftLeg"), "Shin", "Foot");
        _right = new WalkerLimb(_rig.GetNode<Node3D>("RightLeg"), "Shin", "Foot");
        _support = new WalkerLimb(leftArm, "Brace", "Claw");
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
        // The pressure gauge rests low; it used to show the removed wire charge (2026-12-18).
        _body.GetNode<Node3D>("PressureGauge/Needle").Rotation = new Vector3(0, 0, Mathf.DegToRad(Mathf.Lerp(120, -105, .22f)));
        _rigRest = _rig.Position; _lastPosition = _unit.GlobalPosition;
        _unit.StateChanged += OnStateChanged;
        ProcessPriority = 10;
        _ready = true;
        Pose(0);
    }

    public override void _Process(double delta)
    {
        if (!_ready) return;
        float dt = Mathf.Max(0, (float)delta);
        Vector3 position = _unit.GlobalPosition;
        float distance = position.DistanceTo(_lastPosition); _lastPosition = position;
        if (_unit.IsDying || !_unit.IsVisibleInTree())
        {
            if (_unit.IsDying) { _contacts.Hide(); SetProcess(false); }
            return;
        }
        float moving = dt > 0 && distance > .00001f && distance < 1 ? 1 : 0;
        _walk = Mathf.MoveToward(_walk, moving, dt * 10);
        if (moving > 0)
        {
            float before = _stride;
            _stride = Mathf.PosMod(_stride + distance / (_rig.GlobalBasis.Z.Length() * StrideLength), 1);
            // Feet land when their phase (stride + .33 / .83) wraps: stride crossing .67 and .17.
            if (Crossed(before, _stride, .67f)) Footfall("LeftLeg/Shin/Foot");
            if (Crossed(before, _stride, .17f)) Footfall("RightLeg/Shin/Foot");
        }
        Pose(dt);
    }

    private static bool Crossed(float before, float after, float mark) =>
        before <= after ? before < mark && after >= mark : before < mark || after >= mark;

    private void Footfall(string foot)
    {
        if (_walk < .5f || _unit.GetNodeOrNull<MachineWeight>("MachineWeight") is not { } weight) return;
        weight.FootfallDriven = true;
        weight.Stomp(_rig.GetNode<Node3D>(foot).GlobalPosition);
    }

    private float SwingPhase(float start, float end) =>
        Mathf.SmoothStep(0, 1, Mathf.Clamp((_swing - start) / (end - start), 0, 1));

    private void Pose(float dt)
    {
        _swing = Mathf.Min(1, _swing + dt / .64f);
        bool resting = _swing == 1 && _walk == 0;
        if (!resting || !_atRest)
        {
            float gait = _walk;
            float step = Mathf.Sin(_stride * Mathf.Tau) * gait;
            // Dip as weight transfers onto the extended claw, rise as it swings through.
            float dip = -.055f * gait * Mathf.Cos((_stride - .14f) * Mathf.Tau);
            _rig.Rotation = Vector3.Zero;
            _rig.Position = _rigRest + Vector3.Up * dip * _rig.Scale.Y;
            _left.Place(Stride(.33f, .16f, gait, dip), Vector3.Zero);
            _right.Place(Stride(.83f, .16f, gait, dip), Vector3.Zero);
            _support.Place(Stride(0, .23f, gait, dip), Vector3.Zero);
            PoseUpperBody(step);
            _contacts.SetInstanceShaderParameter("left_foot", _left.Contact(_contacts));
            _contacts.SetInstanceShaderParameter("right_foot", _right.Contact(_contacts));
            _contacts.SetInstanceShaderParameter("claw", _support.Contact(_contacts));
            _contacts.SetInstanceShaderParameter("hammer", _contacts.ToLocal(_hammerContact.GlobalPosition));
        }
        _atRest = resting;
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

    private void PoseUpperBody(float step)
    {
        // Pivot the boiler around the planted brace. The cockpit is a separate
        // breakup part, but always moves with the boiler while the unit is alive.
        float wind = 0, lift = 0, impact = 0;
        if (_swing < 1)
        {
            wind = SwingPhase(0, .32f) * (1 - SwingPhase(.32f, .55f));
            lift = SwingPhase(.035f, .37f) * (1 - SwingPhase(.37f, .59f));
            impact = SwingPhase(.32f, .56f) * (1 - SwingPhase(.65f, 1));
        }
        var turn = Basis.FromEuler(new Vector3(0, -.12f * wind + .29f * impact + step * .064f, .09f * wind - .078f * impact - step * .025f));
        var pivot = new Transform3D(turn, _leftShoulder - turn * _leftShoulder);
        _body.Transform = pivot * _boilerRest;
        _head.Transform = _body.Transform;

        float carry = _walk;
        _rightArm.Transform = new Transform3D(turn, pivot * _rightShoulder);
        _rightArm.RotateObjectLocal(Vector3.Right,
            carry * .31f - step * .13f + .91f * lift + .48f * impact);
        _hammer.Rotation = new Vector3(.55f * lift - .38f * impact, .18f * impact, 0);
    }

    private void OnStateChanged(UnitState state, bool swung)
    {
        if (_ready && !_unit.IsDying && swung && state.Activity == UnitActivity.Attack) _swing = 0;
    }

    public override void _ExitTree()
    {
        if (!_ready || !GodotObject.IsInstanceValid(_unit)) return;
        _unit.StateChanged -= OnStateChanged;
    }
}
