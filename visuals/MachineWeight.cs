using Godot;

// 기체(램머·타카·수리로봇·타설포)의 무게감(docs/art-direction.md#크기와-겹침).
// 걷는 동안 걸음마다 발 옆에서 흙먼지가 피어오릅니다. 발밑 접지 그림자는 모든 유닛과 같은
// ContactShadow.AttachUnit 하나만 씁니다(여기서 또 깔면 두 장이 겹쳐 진하게 테가 지고, 죽을 때 남았다).
// 경기 줌에서 기체가 땅을 딛고 선 무거운 덩어리로 읽히게 하는 연출만 하며 충돌·선택은 그대로입니다.
public partial class MachineWeight : Node3D
{
    private const float DustLife = .9f;
    private static readonly Color DustColor = new("e2d3b0");
    private static Texture2D _softDot;
    private static QuadMesh _dustMesh;
    private static PlaneMesh _groundMesh;

    // 먼지가 피는 발 간격(반지름)과 걸음 간격(초). 기체마다 Unit이 정합니다.
    public float Radius = .8f, Stride = .45f;
    // 걸음 애니메이션이 발 딛는 순간을 직접 알려 주면(Stomp) 시간 간격 먼지는 쓰지 않는다.
    public bool FootfallDriven;
    private Vector3 _last;
    private float _clock;
    private bool _left;

    public override void _Ready()
    {
        _last = GetParent<Node3D>().GlobalPosition;
    }

    public override void _Process(double delta)
    {
        Vector3 now = GetParent<Node3D>().GlobalPosition;
        bool moving = new Vector2(now.X - _last.X, now.Z - _last.Z).LengthSquared() > .002f * .002f;
        _last = now;
        if (FootfallDriven) return;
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

    // 발이 땅에 닿은 자리에서 먼지를 피운다(땅 높이로 내림).
    public void Stomp(Vector3 foot)
    {
        if (IsVisibleInTree()) Puff(new Vector3(foot.X, GetParent<Node3D>().GlobalPosition.Y, foot.Z), 0);
    }

    // 한 걸음의 먼지(2026-12-16 사용자 "바닥에 아주 살짝 먼지"): 발밑 바닥에 옅은 흙빛 원이 깔려
    // 퍼지고, 낮은 먼지 덩이 넷이 발 둘레로 밀려 나가며 거의 뜨지 않은 채 옅어진다.
    private void Puff(Vector3 foot, float side)
    {
        Vector3 right = GetParent().GetNodeOrNull<Node3D>("Visual")?.GlobalBasis.X.Normalized() ?? Vector3.Right;
        Vector3 center = foot + right * side;
        float size = Mathf.Max(.6f, Radius);
        Spawn(center + Vector3.Up * .03f, Vector3.Zero, size * .5f, size * 1.7f, .5f, false);
        for (int i = 0; i < 4; i++)
        {
            float angle = i * Mathf.Tau / 4 + .4f;
            Vector3 outward = new(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            Spawn(center + outward * size * .25f + Vector3.Up * .08f, outward * size * .45f + Vector3.Up * .1f,
                size * .35f, size * .85f, .55f, true);
        }
    }

    private void Spawn(Vector3 at, Vector3 drift, float from, float to, float alpha, bool billboard)
    {
        var material = new StandardMaterial3D
        {
            AlbedoColor = new Color(DustColor, alpha),
            AlbedoTexture = SoftDot(),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = billboard ? BaseMaterial3D.BillboardModeEnum.Enabled : BaseMaterial3D.BillboardModeEnum.Disabled
        };
        var dust = new MeshInstance3D
        {
            Mesh = billboard ? _dustMesh ??= new QuadMesh { Size = Vector2.One } : _groundMesh ??= new PlaneMesh { Size = Vector2.One },
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            TopLevel = true
        };
        AddChild(dust);
        dust.GlobalPosition = at;
        dust.Scale = Vector3.One * from;
        Tween tween = dust.CreateTween().SetParallel();
        tween.TweenProperty(dust, "scale", Vector3.One * to, DustLife).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(dust, "global_position", at + drift, DustLife).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(material, "albedo_color:a", 0f, DustLife).SetEase(Tween.EaseType.In);
        tween.Chain().TweenCallback(Callable.From(dust.QueueFree));
    }

    internal static Texture2D SoftDot()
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
