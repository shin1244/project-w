using Godot;
using System;

// 타카가 쏜 철근 하나. 화면 연출이며 피해는 서버가 이미 정했다. 총알은 곧게, 박격포는 포물선으로 날아가
// 표적에 박힌 채 잠깐 머문다. 날아가는 동안 표적이 움직이면 그만큼 따라가고, 표적이나 쏜 유닛이 안 보이면 사라진다.
public partial class TakaRebar : Node3D
{
    private const float Gravity = 34, SpikeSpeed = 34;

    // 검은 헤비 위에서 회색 철근은 묻히므로 날아가는 동안은 밝게 칠한다.
    private static readonly StandardMaterial3D Bright = new()
    {
        AlbedoColor = new Color("dfe3e2"), Metallic = .25f, Roughness = .5f,
        EmissionEnabled = true, Emission = new Color("cfd6d6"), EmissionEnergyMultiplier = .28f
    };

    private Unit _shooter;
    private Node3D _target;
    private ProjectileTrail _trail;
    private Vector3 _from, _offset;
    private float _age, _flight, _stuck, _gravity;
    private Action<Vector3> _landed;

    // from은 철근 끝이 떠나는 자리, to는 박힐 자리(세계 좌표). loft는 0(낮게)..1(높게).
    public void Launch(Unit shooter, Node3D target, Mesh mesh, Vector3 from, Vector3 to, bool lob, float loft, float delay, Action<Vector3> landed)
    {
        (_shooter, _target, _from, _offset, _landed) = (shooter, target, from, to - target.GlobalPosition, landed);
        _age = -delay;
        _flight = lob ? Mathf.Lerp(.36f, .86f, loft) : Mathf.Max(.05f, from.DistanceTo(to) / SpikeSpeed);
        _gravity = lob ? Gravity : 0;
        _stuck = lob ? .9f : .35f;
        TopLevel = true;
        shooter.AddChild(this);
        AddChild(new MeshInstance3D
        {
            Name = "Bar", Mesh = mesh, MaterialOverride = Bright, Scale = lob ? new Vector3(1.55f, 1.55f, 1.1f) : new Vector3(1.8f, 1.8f, 1.3f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        Place(0);
        Visible = delay <= 0;
        // 꼬리는 자리를 잡은 뒤에 붙여야 원점에서부터 줄이 생기지 않는다.
        _trail = new ProjectileTrail
        {
            Name = "Trail", Life = lob ? .2f : .1f, Width = lob ? .26f : .42f, HeadColor = new Color(1, .9f, .7f, lob ? .55f : .8f), Recording = Visible
        };
        AddChild(_trail);
    }

    public override void _Process(double delta)
    {
        if (!Seen(_target) || _shooter.IsDying || !_shooter.IsVisibleInTree()) { QueueFree(); return; }
        _age += (float)delta;
        if (_age < 0) return;
        Visible = true;
        Place(Mathf.Min(_age, _flight));
        _trail.Recording = _landed != null;
        if (_age >= _flight && _landed != null)
        {
            _landed(GlobalPosition);
            _landed = null;
        }
        if (_age > _flight + _stuck) QueueFree();
    }

    private void Place(float t)
    {
        Vector3 to = _target.GlobalPosition + _offset;
        Vector3 speed = (to - _from) / _flight + Vector3.Up * (_gravity * _flight * .5f), way = speed + Vector3.Down * (_gravity * t);
        Vector3 at = _from + speed * t + Vector3.Down * (_gravity * t * t * .5f);
        if (way.IsZeroApprox()) way = Vector3.Down;
        way = way.Normalized();
        GlobalTransform = new Transform3D(Basis.LookingAt(way, Mathf.Abs(way.Y) > .98f ? Vector3.Forward : Vector3.Up), at);
    }

    // 겨누고 맞힐 수 있게 화면에 보이는 표적인지.
    public static bool Seen(Node3D target) => target != null && IsInstanceValid(target) && target.IsInsideTree()
        && target.IsVisibleInTree() && !target.IsQueuedForDeletion() && target is not Unit { IsDying: true };
}
