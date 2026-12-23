using Godot;

// ASH의 경기 연출. 서버 상태만 따라가며 규칙은 바꾸지 않는다. 자세는 AshRig, 증기와 수리 효과는 AshEffects가 맡는다.
//  - 걷기: 화면에서 움직인 거리.
//  - 모드 전환: SIEGE_STATE 진행률.
//  - 수리: HEALING이 알려 준 아군 한 기. 이동 모드는 팔을 뻗고, 현장 모드는 크레인이 그 아군을 따라간다.
public partial class AshAnimation : Node
{
    private Unit _unit;
    private Node3D _visual, _model;
    private AshRig _rig;
    private Vector3 _lastPosition;
    private readonly SiteModeClock _mode = new();
    private bool _shown, _walking;
    private uint _patientId;
    private SiegeMode _heardMode;
    // 네 발이 디딘 방향(세계 기준). 고치는 동안과 현장 모드에서는 유닛이 아군을 향해 돌아도 하체를 이 방향에 묶어 둔다.
    private float _heading;

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        _visual = _unit.GetNode<Node3D>("Visual");
        _model = _visual.GetNode<Node3D>("Rig");
        _rig = new AshRig(_model);
        _rig.Pose(_mode.Seconds, _mode.Packing, 0);
        _lastPosition = _unit.GlobalPosition;
        ProcessPriority = 10;
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Max(0, (float)delta), distance = _unit.GlobalPosition.DistanceTo(_lastPosition);
        _lastPosition = _unit.GlobalPosition;
        if (_unit.IsDying)
        {
            _rig.Stop();
            SetProcess(false);
            return;
        }
        bool shown = _unit.IsVisibleInTree(), appeared = shown && !_shown;
        if (appeared) _rig.Resume();
        _shown = shown;
        _mode.Follow(_unit.Siege, _unit.RenderTick, dt);
        if (!shown) return;
        // 발 먼지는 SteamLegs가 디디는 순간에 낸다.
        if (_unit.GetNodeOrNull<MachineWeight>("MachineWeight") is { } weight) weight.FootfallDriven = true;
        _walking = distance > .0005f && distance < 1;
        Face(dt, appeared);
        _rig.Walk(_walking ? distance / Scale : 0, dt);
        Node3D target = _unit.HealingTarget;
        _rig.Mend(target == null ? null : Measure(target));
        Listen(target);
        _rig.Pose(_mode.Seconds, _mode.Packing, dt);
    }

    private float Scale => _model.GlobalBasis.X.Length();
    private bool Planted => !_walking && _unit.HealingTargetId != 0 || _unit.Siege is { } siege && siege.Mode != SiegeMode.Mobile;

    private void Face(float dt, bool appeared)
    {
        float yaw = _visual.GlobalRotation.Y;
        if (appeared) _heading = yaw;
        // 다시 걸으면 무겁게 돌아 유닛이 보는 쪽을 따라잡는다.
        else if (!Planted) _heading = Mathf.RotateToward(_heading, yaw, dt * 12);
        _model.Rotation = new Vector3(0, Mathf.AngleDifference(yaw, _heading), 0);
    }

    private AshRig.Patient Measure(Node3D target)
    {
        // 체력바는 머리 위에 떠 있으니 그만큼 뺀 높이를 아군의 키로 본다.
        float bar = target is Unit unit ? unit.HealthBarHeight : 1, radius = target is Unit body ? body.BodyRadius : 1;
        return new AshRig.Patient(_model.ToLocal(target.GlobalPosition), radius / Scale, Mathf.Max(.4f, bar - .4f) / Scale);
    }

    private void Listen(Node3D target)
    {
        SiegeMode mode = _unit.Siege?.Mode ?? SiegeMode.Mobile;
        if (mode == SiegeMode.Deploying && _heardMode != mode) Sfx.At("ash-deploy", _unit.GlobalPosition);
        uint patient = target == null ? 0 : _unit.HealingTargetId;
        if (patient != 0 && (patient != _patientId || mode != _heardMode))
            Sfx.At(mode == SiegeMode.Deployed ? "ash-crane-tether" : "ash-weld", _unit.GlobalPosition);
        _patientId = patient;
        _heardMode = mode;
    }
}
