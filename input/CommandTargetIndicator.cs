using Godot;

// 마지막으로 명령을 내린 대상을 표시합니다. 서버의 명령 승인/공격 판정과는 별개입니다.
public sealed class CommandTargetIndicator
{
    public Node3D Target { get; private set; }
    private MeshInstance3D _ring;

    public void Show(Node3D target)
    {
        if (Target == target && GodotObject.IsInstanceValid(_ring)) return;
        Clear();
        bool gather = target is ResourceNode or EtherSourceView;
        float radius = gather ? 1.18f : 0.84f;
        if (target is Building building)
            radius = building.GetMeta("footprint").AsVector2I().X * 0.7072f + 0.08f;
        _ring = new MeshInstance3D
        {
            Name = "CommandTargetRing",
            Position = new Vector3(0, 0.055f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new TorusMesh { InnerRadius = radius, OuterRadius = radius + 0.075f, Rings = 48, RingSegments = 8 },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = gather ? new Color(1, 0.8f, 0.06f) : new Color(1, 0.12f, 0.08f)
            }
        };
        Target = target;
        target.AddChild(_ring); // 유닛이 움직이면 원도 같이 움직이며, 모델의 기울기와는 독립적입니다.
    }

    // 이동·공격 이동 목적지: 서버 응답을 기다리지 않고 클릭한 자리에 짧게 수축하며 사라지는 고리를 남깁니다.
    public void ShowGround(Node3D parent, Vector3 point, bool attack)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = attack ? new Color(1, 0.35f, 0.15f, 0.95f) : new Color(0.35f, 0.95f, 0.55f, 0.95f)
        };
        var ring = new MeshInstance3D
        {
            Name = "MoveMarker",
            Position = new Vector3(point.X, 0.06f, point.Z),
            Scale = Vector3.One * 1.5f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new TorusMesh { InnerRadius = 0.42f, OuterRadius = 0.52f, Rings = 40, RingSegments = 8 },
            MaterialOverride = material
        };
        parent.AddChild(ring);
        Tween tween = ring.CreateTween().SetParallel();
        tween.TweenProperty(ring, "scale", Vector3.One * 0.75f, 0.45)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(material, "albedo_color:a", 0f, 0.45).SetDelay(0.12);
        tween.Chain().TweenCallback(Callable.From(ring.QueueFree));
    }

    public void Refresh()
    {
        if (!GodotObject.IsInstanceValid(Target) || !Target.IsInsideTree() || Target.IsQueuedForDeletion() ||
            Target is Unit { IsDying: true } || Target is ResourceNode { Amount: <= 0 })
            Clear();
    }

    public void Clear()
    {
        if (GodotObject.IsInstanceValid(_ring))
        {
            _ring.Hide();
            _ring.Name = "ExpiredTargetRing";
            _ring.QueueFree();
        }
        _ring = null;
        Target = null;
    }
}
