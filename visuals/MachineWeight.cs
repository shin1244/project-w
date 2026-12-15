using Godot;

// 기체(스팀돌격병·공압사수·수리로봇·증기포격차)의 무게감(docs/art-direction.md#크기와-겹침).
// 발밑에 짙은 접지 그림자를 깔고, 걷는 동안 걸음마다 발 옆에서 흙먼지가 피어오릅니다.
// 경기 줌에서 기체가 땅을 딛고 선 무거운 덩어리로 읽히게 하는 연출만 하며 충돌·선택은 그대로입니다.
public partial class MachineWeight : Node3D
{
    private const float DustLife = .7f;
    private static readonly Color DustColor = new("b9a98c");
    private static StandardMaterial3D _shadowMaterial;
    private static Texture2D _softDot;
    private static QuadMesh _dustMesh;

    // 발밑 그림자 반지름과 걸음 간격(초). 기체마다 Unit이 정합니다.
    public float Radius = .8f, Stride = .45f;
    private Vector3 _last;
    private float _clock;
    private bool _left;

    public override void _Ready()
    {
        AddChild(new MeshInstance3D
        {
            Name = "ContactShadow",
            Mesh = new PlaneMesh { Size = Vector2.One * Radius * 2.6f },
            MaterialOverride = ShadowMaterial(),
            Position = new Vector3(0, .025f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        _last = GetParent<Node3D>().GlobalPosition;
    }

    public override void _Process(double delta)
    {
        Vector3 now = GetParent<Node3D>().GlobalPosition;
        bool moving = new Vector2(now.X - _last.X, now.Z - _last.Z).LengthSquared() > .002f * .002f;
        _last = now;
        if (!moving || !IsVisibleInTree())
        {
            _clock = Stride * .8f; // 다시 걷기 시작하면 첫걸음이 곧 찍힌다.
            return;
        }
        _clock += (float)delta;
        if (_clock < Stride) return;
        _clock = 0;
        _left = !_left;
        Puff(now, (_left ? -1 : 1) * Radius * .45f);
    }

    // 한 걸음의 먼지: 작은 덩이 셋이 발 둘레로 퍼지며 옅어진다.
    private void Puff(Vector3 foot, float side)
    {
        Vector3 right = GetParent().GetNodeOrNull<Node3D>("Visual")?.GlobalBasis.X.Normalized() ?? Vector3.Right;
        for (int i = 0; i < 3; i++)
        {
            var material = new StandardMaterial3D
            {
                AlbedoColor = new Color(DustColor, .75f),
                AlbedoTexture = SoftDot(),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled
            };
            var dust = new MeshInstance3D
            {
                Mesh = _dustMesh ??= new QuadMesh { Size = new Vector2(.7f, .7f) },
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                TopLevel = true
            };
            AddChild(dust);
            float angle = i * 2.1f;
            Vector3 offset = right * side + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * .25f;
            dust.GlobalPosition = foot + offset + Vector3.Up * .15f;
            dust.Scale = Vector3.One * .5f;
            Tween tween = dust.CreateTween().SetParallel();
            tween.TweenProperty(dust, "scale", Vector3.One * 1.5f, DustLife).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            tween.TweenProperty(dust, "global_position", dust.GlobalPosition + offset * .6f + Vector3.Up * .35f, DustLife).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(material, "albedo_color:a", 0f, DustLife);
            tween.Chain().TweenCallback(Callable.From(dust.QueueFree));
        }
    }

    private static StandardMaterial3D ShadowMaterial()
    {
        if (_shadowMaterial != null) return _shadowMaterial;
        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0, 0, 0, .62f));
        gradient.SetColor(1, new Color(0, 0, 0, 0));
        gradient.AddPoint(.55f, new Color(0, 0, 0, .45f));
        return _shadowMaterial = new StandardMaterial3D
        {
            AlbedoTexture = Radial(gradient, 64),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
    }

    private static Texture2D SoftDot()
    {
        if (_softDot != null) return _softDot;
        var gradient = new Gradient();
        gradient.SetColor(0, Colors.White);
        gradient.SetColor(1, new Color(1, 1, 1, 0));
        return _softDot = Radial(gradient, 32);
    }

    private static GradientTexture2D Radial(Gradient gradient, int size) => new()
    {
        Gradient = gradient, Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(.5f, .5f), FillTo = new Vector2(1f, .5f), Width = size, Height = size
    };
}
