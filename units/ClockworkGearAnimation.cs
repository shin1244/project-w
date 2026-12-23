using Godot;

// Presentation only, for the melee clockwork gears (ClockworkGearRig): a stiff wind-up waddle from
// rendered motion, and a raise-and-chop of the weapon arm on each server swing (STATE swing number).
// The ranged and healer gears keep NailerAnimation and GearHealerAnimation.
public partial class ClockworkGearAnimation : Node
{
    private const float SwingSeconds = .42f;

    private Unit _unit;
    private readonly IdleMotion _idle = new(2.4f, .4f);
    private Node3D _head, _body, _leftArm, _rightArm, _leftLeg, _rightLeg;
    private Vector3 _rest, _leftRest, _rightRest, _lastPosition;
    private bool _positionKnown;
    private float _stride, _walk, _swing = 1;

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        var rig = _unit.GetNode<Node3D>("Visual/Rig");
        _body = rig.GetNode<Node3D>("Body");
        _head = _body.GetNode<Node3D>("Head");
        _leftArm = _body.GetNode<Node3D>("LeftArm");
        _rightArm = _body.GetNode<Node3D>("RightArm");
        _leftLeg = rig.GetNode<Node3D>("LeftLeg");
        _rightLeg = rig.GetNode<Node3D>("RightLeg");
        _rest = _body.Position;
        // Shield up in front, weapon held out: the pose the swings start from.
        _leftRest = new Vector3(.45f, 0, -.08f);
        _rightRest = new Vector3(.3f, 0, .05f);
        _unit.StateChanged += OnStateChanged;
        Pose(0, 0);
    }

    public override void _Process(double delta)
    {
        if (_unit.IsDying) { SetProcess(false); return; }
        float dt = (float)delta;
        Vector3 position = _unit.GlobalPosition;
        float distance = _positionKnown ? position.DistanceTo(_lastPosition) : 0;
        _lastPosition = position;
        _positionKnown = true;
        // Spawn and reconnect jumps are not steps; the server still owns speed and movement.
        float moving = dt > 0 && distance < 1 && _unit.State.Activity is UnitActivity.Idle or UnitActivity.Guard
            ? Mathf.Clamp(distance / dt / 4, 0, 1) : 0;
        _walk = Mathf.MoveToward(_walk, moving, dt * 8);
        if (distance < 1) _stride += distance * 5.5f;
        _swing = Mathf.Min(1, _swing + dt / SwingSeconds);
        _idle.Advance(_walk <= 0 && _swing >= 1 && _unit.State.Activity is UnitActivity.Idle or UnitActivity.Guard, dt);
        Pose(Mathf.Sin(_stride) * _walk, Chop(_swing));
    }

    // 0 at rest, up to 1 with the weapon raised, then a fast chop past rest (negative) and back.
    private static float Chop(float t) => t < .4f ? Mathf.SmoothStep(0, 1, t / .4f)
        : t < .55f ? Mathf.Lerp(1, -.45f, (t - .4f) / .15f)
        : Mathf.Lerp(-.45f, 0, Mathf.SmoothStep(0, 1, (t - .55f) / .45f));

    private void Pose(float gait, float chop)
    {
        // Wind-up toys walk on stiff legs and rock from side to side.
        _leftLeg.Rotation = new Vector3(gait * .5f, 0, 0);
        _rightLeg.Rotation = new Vector3(-gait * .5f, 0, 0);
        // Standing, one tips from leg to leg and turns its head to look about, weapon lagging behind.
        _body.Position = _rest + Vector3.Up * Mathf.Abs(gait) * .03f + Vector3.Right * _idle.Shift * .03f;
        _body.Rotation = new Vector3(Mathf.Max(0, chop) * -.06f, chop * .12f + _idle.Look * .12f, gait * .07f - _idle.Shift * .07f);
        _head.Rotation = new Vector3(0, _idle.Look * .6f, 0);
        _leftArm.Rotation = _leftRest + new Vector3(-gait * .15f + _idle.Breath * .06f, 0, 0);
        _rightArm.Rotation = _rightRest + new Vector3(gait * .25f + chop * 1.5f - _idle.Breath * .12f, 0, -Mathf.Abs(chop) * .15f);
    }

    private void OnStateChanged(UnitState state, bool swung)
    {
        if (swung && state.Activity == UnitActivity.Attack) _swing = 0; // Historical swings in a snapshot do not replay.
        if (state.Activity == UnitActivity.Stun) { _swing = 1; _walk = 0; }
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(_unit)) _unit.StateChanged -= OnStateChanged;
    }
}
