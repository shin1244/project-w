using Godot;

// 파일럿 모델은 모두 새로 디자인할 예정이라, 그때까지 넷 다 색만 다른 같은 캡슐로 보여 준다(2026-12-24 사용자 결정).
// 옛 리그는 관절만 남기고 그림을 지운다. 동작과 스킬 연출이 관절 자리를 쓰므로 새 모델이 들어올 때까지 둔다.
// 장면에서 Rig 뒤에 두어, Unit._Ready가 재질과 테두리를 모으기 전에 끝난다.
public partial class PilotCapsule : Node3D
{
    private const float Radius = .7f, Height = 2.5f;

    private static CapsuleMesh _mesh;

    public override void _Ready()
    {
        var visual = GetParent<Node3D>();
        var rig = visual.GetNode<Node3D>("Rig");
        foreach (MeshInstance3D mesh in rig.FindChildren("*", nameof(MeshInstance3D), true, false)) mesh.Mesh = null;

        _mesh ??= new CapsuleMesh { Radius = Radius, Height = Height, RadialSegments = 32, Rings = 8 };
        var body = new MeshInstance3D
        {
            Name = "Capsule", Mesh = _mesh,
            // 이름이 team_cloth인 재질은 Unit이 파일럿 고유색(UnitCatalog.PilotColor)으로 칠한다.
            MaterialOverride = new StandardMaterial3D { ResourceName = "team_cloth", Roughness = .9f }
        };
        // 몸통 관절에 달아 걷기·공격·스킬 때 함께 움직이되, 옛 리그의 자리와 배율은 따르지 않는다.
        var joint = rig.GetNode<Node3D>("Body");
        joint.AddChild(body);
        body.GlobalTransform = visual.GlobalTransform * new Transform3D(Basis.Identity, Vector3.Up * (Height / 2));
    }
}
