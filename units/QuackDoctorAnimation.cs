using Godot;

// The server selects the patient. Only move the hardware and operator locally.
public partial class QuackDoctorAnimation : Node
{
    private Unit _unit;
    private QuackDoctorRig _rig;
    private WalkerLimb _left, _right;
    private Node3D _body, _basket, _pilot, _wrench, _hook, _torch, _clamp, _sparks, _elbow;
    private Vector3 _last, _seat, _rest;
    private float _phase, _walk, _reach, _time, _jab = 1;
    private bool _known;

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        _rig = _unit.GetNode<QuackDoctorRig>("Visual/Rig");
        _left = new WalkerLimb(_rig.GetNode<Node3D>("LeftLeg"), "Knee", "Foot");
        _right = new WalkerLimb(_rig.GetNode<Node3D>("RightLeg"), "Knee", "Foot");
        _body = _rig.GetNode<Node3D>("Body");
        _basket = _body.GetNode<Node3D>("Basket");
        _seat = _basket.Position;
        _rest = _body.Position;
        _pilot = _basket.GetNode<Node3D>("Pilot");
        _wrench = _pilot.GetNode<Node3D>("Wrench");
        _hook = _body.GetNode<Node3D>("Crane/Hook");
        _torch = _body.GetNode<Node3D>("RightArm");
        _elbow = _torch.GetNode<Node3D>("Forearm");
        _clamp = _body.GetNode<Node3D>("LeftArm");
        _sparks = _elbow.GetNode<Node3D>("Tool/BeamOrigin/Sparks");
        _unit.StateChanged += OnStateChanged;
    }

    private void Step(WalkerLimb leg, float phase, float stride)
    {
        float t = Mathf.PosMod(phase, 1);
        float swing = Mathf.Clamp((t - .55f) / .45f, 0, 1);
        float z = (t - .275f - Mathf.SmoothStep(0, 1, swing)) * stride;
        leg.Place(new Vector3(0, Mathf.Sin(Mathf.Pi * Mathf.Pow(swing, .8f)) * .24f, z) * _walk, Vector3.Zero);
    }

    public override void _Process(double delta)
    {
        if (_unit.IsDying) { _sparks.Hide(); SetProcess(false); return; }
        float dt = (float)delta;
        float distance = _known ? _unit.GlobalPosition.DistanceTo(_last) : 0;
        _last = _unit.GlobalPosition;
        _known = true;
        _time += dt;
        // Long strides keep the footfall rate of a heavy machine at the server's speed (2026-12-16).
        const float stride = 2.2f;
        if (distance >= 1) distance = 0;
        float before = _phase;
        _phase = Mathf.PosMod(_phase + distance / (stride * _rig.GlobalBasis.Z.Length()), 1);
        // Left lands as its phase wraps to 0, right as the shared phase crosses .5.
        if (_walk > .5f && distance > 0 && _unit.GetNodeOrNull<MachineWeight>("MachineWeight") is { } weight)
        {
            weight.FootfallDriven = true;
            if (_phase < before) weight.Stomp(_rig.GetNode<Node3D>("LeftLeg/Knee/Foot").GlobalPosition);
            if (before < .5f && _phase >= .5f) weight.Stomp(_rig.GetNode<Node3D>("RightLeg/Knee/Foot").GlobalPosition);
        }
        _walk = Mathf.MoveToward(_walk, distance > .0001f ? 1 : 0, dt * 9);
        Step(_left, _phase, stride);
        Step(_right, _phase + .5f, stride);
        float roll = Mathf.Sin(_phase * Mathf.Tau) * _walk;
        bool working = _unit.HealingTargetId != 0;
        _reach = Mathf.MoveToward(_reach, working ? 1 : 0, dt * 2);
        float work = Mathf.SmoothStep(0, 1, _reach);
        _jab = Mathf.Min(1, _jab + dt / .36f);
        float jab = Mathf.Sin(_jab * Mathf.Pi);
        float turn = Mathf.Sin(_time * 7) * work;
        // The body drops onto each planted foot and recovers slowly (feet land at phase 0 and .5).
        float fall = Mathf.PosMod(_phase * 2, 1);
        float impact = (fall < .12f ? Mathf.SmoothStep(0, 1, fall / .12f) : 1 - Mathf.SmoothStep(0, 1, (fall - .12f) / .6f)) * _walk;
        _body.Position = _rest + Vector3.Down * (.09f * impact);
        _body.Rotation = new(-.136f * work - .03f * impact, .035f * roll, -.05f * roll);
        _basket.Position = _seat + Vector3.Forward * (.263f * work);
        _basket.Rotation = new(.136f * work, 0, 0);
        _pilot.Rotation = new(-.38f * work + .043f * turn, 0, 0);
        _wrench.Rotation = new(-.65f * work, 0, -.43f * turn + (_rig.Overtime ? .56f : 0));
        _hook.Rotation = new(.136f * work + roll * .16f, 0, roll * .074f);
        _torch.Rotation = new(.46f * work + .32f * jab - .13f * roll, -.18f * work, 0);
        _elbow.Rotation = new(.18f * work + .049f * turn, 0, 0);
        _clamp.Rotation = new(.51f * work + .13f * roll, .22f * work, 0);
        _sparks.Visible = working && work > .78f && Mathf.Sin(_time * 33) > -.18f;
        _sparks.Rotation = new(0, 0, _time * 5);
    }

    private void OnStateChanged(UnitState state, bool swung)
    {
        if (swung) _jab = 0;
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(_unit)) _unit.StateChanged -= OnStateChanged;
    }
}
