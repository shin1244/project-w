using Godot;

// 크루 외형 전용. 피해·채집량·이동은 계산하지 않습니다.
public partial class CrewAnimation : Node
{
    private Unit _unit;
    private AnimationPlayer _player;
    private Node3D _axe;
    private Node3D _wood;
    private Node3D _oil;
    private bool _attackSwing;
    private Node3D _gatherTarget;
    // 이만큼 가만히 서 있으면 쉬는 동작을 튼다. 걷는 동안과 잠깐 멈춘 사이에는 Idle 자세로 있다.
    private const float RestAfter = .7f;
    private Vector3 _lastPosition;
    private float _still;

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        _player = _unit.GetNode<AnimationPlayer>("AnimationPlayer");
        _axe = _unit.GetNode<Node3D>("Visual/Torso/RightArm/Axe");
        _wood = _unit.GetNode<Node3D>("Visual/Torso/CarriedWood");
        _oil = _unit.GetNode<Node3D>("Visual/Torso/CarriedOil");
        _unit.StateChanged += OnStateChanged;
        _player.AnimationFinished += OnAnimationFinished;
        RefreshPose();
    }

    private void OnStateChanged(UnitState state, bool swung)
    {
        if (swung && state.Activity != UnitActivity.Gather)
        {
            _attackSwing = true;
            Play("Swing", restart: true);
        }
        else
        {
            if (state.Activity == UnitActivity.Gather) _attackSwing = false;
            // 마지막 타격 직후 대상이 사라져도 시작한 휘두르기는 끝까지 보여줍니다.
            RefreshPose();
        }
    }

    private void RefreshPose()
    {
        if (_unit.IsDying) return;
        bool gathering = _unit.State.Activity == UnitActivity.Gather;
        _gatherTarget = gathering ? _unit.ActionTarget : null;
        if (gathering && IsPumpGather)
        {
            // 전환 직전의 다른 자원은 실제로 반납할 때까지 그대로 보여 줍니다.
            Play(_unit.State.Carrying > 0 && _unit.State.CarryType != PumpResource ? "Carry" : "OilWork");
        }
        else if (gathering && _unit.State.FocusId != 0 && _gatherTarget == null)
            Stand();
        else if (_attackSwing || _unit.State.Activity is UnitActivity.Gather or UnitActivity.Build)
            Play("Swing");
        else
            Stand();
    }

    // 시추탑(기름)과 석탄 시추기(목재)에서는 도끼 대신 펌프를 밟습니다.
    private bool IsPumpGather => _unit.ActionTarget is Building { BuildingType: BuildingCatalog.OilDerrick or BuildingCatalog.CoalDrill }
        || _unit.ActionTarget == null && _unit.State.CarryType == ResourceType.Oil;
    private ResourceType PumpResource =>
        _unit.ActionTarget is Building { BuildingType: BuildingCatalog.CoalDrill } ? ResourceType.Wood : ResourceType.Oil;

    // STATE가 먼저 온 재접속에서도 건물이 나타나는 즉시 채집 자세를 갱신합니다.
    public override void _Process(double delta)
    {
        if (_unit.IsDying) { SetProcess(false); return; }
        bool resting = _still > RestAfter;
        _still = _unit.GlobalPosition.IsEqualApprox(_lastPosition) ? _still + (float)delta : 0;
        _lastPosition = _unit.GlobalPosition;
        bool gathering = _unit.State.Activity == UnitActivity.Gather;
        if (gathering && _unit.ActionTarget != _gatherTarget || resting != _still > RestAfter) RefreshPose();
    }

    private void Stand()
    {
        if (_unit.State.Carrying > 0) Play("Carry");
        else if (_still <= RestAfter) Play("Idle");
        else if (_player.CurrentAnimation != "Rest")
        {
            Play("Rest");
            // 모여 쉬는 크루들이 똑같이 움직이지 않게 한다.
            _player.Seek(GD.Randf() * _player.CurrentAnimationLength);
        }
    }

    private void Play(StringName animation, bool restart = false)
    {
        _wood.Visible = animation == "Carry" && _unit.State.CarryType != ResourceType.Oil;
        _oil.Visible = animation == "Carry" && _unit.State.CarryType == ResourceType.Oil;
        _axe.Visible = animation != "Carry" && animation != "OilWork";
        if (!restart && _player.IsPlaying() && _player.CurrentAnimation == animation) return;
        if (restart) _player.Stop();
        _player.Play(animation, customBlend: 0.12);
    }

    private void OnAnimationFinished(StringName animation)
    {
        if (animation != "Swing") return;
        _attackSwing = false;
        RefreshPose();
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(_unit)) _unit.StateChanged -= OnStateChanged;
        if (GodotObject.IsInstanceValid(_player)) _player.AnimationFinished -= OnAnimationFinished;
    }
}
