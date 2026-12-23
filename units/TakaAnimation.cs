using Godot;

// 타카의 경기 연출. 서버 상태만 따라가며 규칙은 바꾸지 않는다. 자세와 효과는 TakaRig, 날아가는 철근은 TakaRebar가 맡는다.
//  - 걷기: 화면에서 움직인 거리.
//  - 모드 전환: SIEGE_STATE 진행률. 공격만으로는 펴지 않는다.
//  - 공격: STATE 공격 번호가 바뀔 때 이동 모드는 총을, 현장 모드는 등 뒤 사출기를 쏜다.
public partial class TakaAnimation : Node
{
    private Unit _unit;
    private Node3D _visual, _model;
    private TakaRig _rig;
    private Vector3 _lastPosition;
    private readonly SiteModeClock _mode = new();
    private bool _shown;
    // 네 발이 디딘 방향(세계 기준). 현장 모드에서는 유닛이 표적을 향해 돌아도 하체를 이 방향에 묶어 둔다.
    private float _heading;

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        _visual = _unit.GetNode<Node3D>("Visual");
        _model = _visual.GetNode<Node3D>("Rig");
        _rig = new TakaRig(_model);
        _rig.Fired += OnFired;
        _rig.Pose(_mode.Seconds, _mode.Packing, 0);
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
        bool shown = _unit.IsVisibleInTree(), appeared = shown && !_shown;
        if (appeared) _rig.Resume();
        _shown = shown;
        if (_mode.Follow(_unit.Siege, _unit.RenderTick, dt)) _rig.CancelAttack();
        if (!shown) return;
        // 발 먼지는 TakaRig가 디디는 순간에 낸다.
        if (_unit.GetNodeOrNull<MachineWeight>("MachineWeight") is { } weight) weight.FootfallDriven = true;
        Face(dt, appeared);
        _rig.Walk(distance < 1 ? distance / Scale : 0, dt);
        Aim();
        _rig.Pose(_mode.Seconds, _mode.Packing, dt);
    }

    private float Scale => _model.GlobalBasis.X.Length();
    private bool Planted => _unit.Siege is { } siege && siege.Mode != SiegeMode.Mobile;

    private void Face(float dt, bool appeared)
    {
        float yaw = _visual.GlobalRotation.Y;
        if (appeared) _heading = yaw;
        // 접은 뒤에는 무겁게 돌아 유닛이 보는 쪽을 따라잡는다.
        else if (!Planted) _heading = Mathf.RotateToward(_heading, yaw, dt * 12);
        _model.Rotation = new Vector3(0, Mathf.AngleDifference(yaw, _heading), 0);
    }

    private void Aim()
    {
        if (_unit.ActionTarget is not { } target || !TakaRebar.Seen(target))
        {
            _rig.AimAhead();
            return;
        }
        float reach = (_unit.Stats is { Range: > 0 } stats ? stats.Range : 7) / Scale;
        _rig.AimAt(_model.ToLocal(HitPoint(target, false)), _model.ToLocal(HitPoint(target, true)), reach);
    }

    // 총은 표적의 앞면 가운데를, 박격포는 위쪽을 맞힌다.
    private Vector3 HitPoint(Node3D target, bool lob)
    {
        // 체력바는 머리 위에 떠 있으니 그만큼 뺀 높이를 표적의 키로 본다.
        float bar = target switch { Unit unit => unit.HealthBarHeight, Building building => building.HealthBarHeight, _ => 1 };
        float radius = target is Unit body ? body.BodyRadius : 1, top = Mathf.Max(.4f, bar - .4f);
        Vector3 back = (_unit.GlobalPosition - target.GlobalPosition).Slide(Vector3.Up).Normalized();
        return target.GlobalPosition + Vector3.Up * (top * (lob ? .8f : .45f)) + back * (radius * (lob ? .4f : 1));
    }

    private void OnStateChanged(UnitState state, bool swung)
    {
        if (_unit.IsDying || !swung || state.Activity != UnitActivity.Attack || !_unit.IsVisibleInTree()) return;
        // 서버는 전환 중에 공격하지 않는다. 늦게 온 메시지로도 쏘지 않는다.
        if (_unit.Siege?.Transitioning == true || !TakaRebar.Seen(_unit.ActionTarget)) return;
        float interval = _unit.Stats is { Interval: > 0 } stats ? stats.Interval : 1.4f;
        // 마지막 프레임 뒤에 유닛이 돌았을 수 있으니 하체 방향부터 다시 맞추고 겨눈다.
        Face(0, false);
        Aim();
        if (_unit.Siege?.Mode == SiegeMode.Deployed) _rig.Volley(Mathf.Max(1, TakaRig.VolleySeconds / interval));
        else _rig.Shoot(Mathf.Max(1, TakaRig.ShotSeconds / interval));
    }

    private void OnFired(Vector3 from, bool lob, int index)
    {
        Node3D target = _unit.ActionTarget;
        if (!TakaRebar.Seen(target)) return;
        Vector3 to = HitPoint(target, lob);
        // 한 줄의 철근은 날아온 방향을 가로질러 나란히, 차례로 꽂힌다.
        if (lob)
        {
            Vector3 along = (to - from).Slide(Vector3.Up).Normalized();
            to += along.Cross(Vector3.Up) * ((index - 1.5f) * .36f) + along * (.12f * (index % 2));
        }
        // 착지 효과와 소리는 한 번 쏠 때 하나만 낸다.
        new TakaRebar().Launch(_unit, target, _rig.Rebar, from, to, lob, _rig.Loft, index * .035f, at => OnLanded(at, target, lob, index));
    }

    private void OnLanded(Vector3 at, Node3D target, bool lob, int index)
    {
        if (index > 0) return;
        _rig.Land(at, target.GlobalPosition.Y, lob);
        Sfx.At(lob ? "taka-mortar-hit" : "taka-rebar-hit", at);
    }

    public override void _ExitTree()
    {
        if (_unit != null) _unit.StateChanged -= OnStateChanged;
    }
}
