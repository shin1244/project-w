using Godot;

// 램머의 경기 연출. 서버 상태만 따라가며 규칙은 바꾸지 않는다. 자세와 효과는 RammerRig가 맡는다.
//  - 걷기: 화면에서 움직인 거리.
//  - 모드 전환: SIEGE_STATE 진행률.
//  - 공격: STATE 공격 번호가 바뀔 때 이동 모드는 휘두르고 현장 모드는 떨어뜨린다.
public partial class RammerAnimation : Node
{
    private Unit _unit;
    private Node3D _model;
    private RammerRig _rig;
    private Vector3 _lastPosition;
    // RammerRig.Pose에 넘기는 전환 시각. 전환이 끝난 뒤에도 흔들림이 가라앉을 때까지 흐른다.
    private float _clock = -1;
    private bool _packing, _shown;

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        _model = _unit.GetNode<Node3D>("Visual/Rig");
        _rig = new RammerRig(_model);
        _rig.Struck += OnStruck;
        _rig.Pose(_clock, _packing, 0);
        _lastPosition = _unit.GlobalPosition;
        _unit.StateChanged += OnStateChanged;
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
        bool shown = _unit.IsVisibleInTree();
        if (shown && !_shown) _rig.Resume();
        _shown = shown;
        FollowMode(dt);
        if (!shown) return;
        // 발 먼지는 RammerRig가 디디는 순간에 낸다.
        if (_unit.GetNodeOrNull<MachineWeight>("MachineWeight") is { } weight) weight.FootfallDriven = true;
        _rig.Walk(distance < 1 ? distance / Scale : 0, dt);
        Aim();
        _rig.Pose(_clock, _packing, dt);
    }

    private float Scale => _model.GlobalBasis.X.Length();

    private void FollowMode(float dt)
    {
        const float length = RammerRig.TransitionSeconds, settled = length + 6;
        SiegeSnapshot? siege = _unit.Siege;
        SiegeMode mode = siege?.Mode ?? SiegeMode.Mobile;
        if (siege is { Transitioning: true } moving)
        {
            bool packing = mode == SiegeMode.Packing;
            if (packing != _packing || _clock < 0 || _clock >= length) _rig.CancelAttack();
            _packing = packing;
            float deployed = moving.DeploymentAt(_unit.RenderTick);
            _clock = (packing ? 1 - deployed : deployed) * length;
            return;
        }
        // 전환을 보지 못했으면(재접속, 시야 밖) 그 모드로 이미 서 있는 자세에서 시작한다.
        bool arrived = _clock >= 0 && _packing == (mode == SiegeMode.Mobile);
        if (arrived) _clock = Mathf.Min(settled, Mathf.Max(length, _clock + dt));
        else
        {
            _packing = false;
            _clock = mode == SiegeMode.Deployed ? settled : -1;
        }
    }

    private void Aim()
    {
        if (_unit.ActionTarget is not Node3D target || !target.IsVisibleInTree())
        {
            _rig.AimAhead();
            return;
        }
        // 체력바는 머리 위에 떠 있으니 그만큼 뺀 높이를 표적의 키로 본다.
        float bar = target switch { Unit unit => unit.HealthBarHeight, Building building => building.HealthBarHeight, _ => 1 };
        _rig.AimAt(_model.ToLocal(target.GlobalPosition), Mathf.Max(0, bar - .4f) / Scale);
    }

    private void OnStateChanged(UnitState state, bool swung)
    {
        if (_unit.IsDying || !swung || state.Activity != UnitActivity.Attack) return;
        // 서버는 전환 중에 공격하지 않는다. 늦게 온 메시지로도 휘두르지 않는다.
        if (_unit.Siege?.Transitioning == true) return;
        float interval = _unit.Stats is { Interval: > 0 } stats ? stats.Interval : 1.35f;
        if (_unit.Siege?.Mode == SiegeMode.Deployed) _rig.Drop(Mathf.Max(1, RammerRig.DropSeconds / interval));
        else _rig.Swing(Mathf.Max(1, RammerRig.SwingSeconds / (interval * .9f)));
    }

    private void OnStruck(Vector3 at, bool heavy)
    {
        if (_unit.IsVisibleInTree()) Sfx.At(heavy ? "rammer-drop-hit" : "rammer-slam", _model.ToGlobal(at));
    }

    public override void _ExitTree()
    {
        if (_unit != null) _unit.StateChanged -= OnStateChanged;
    }
}
