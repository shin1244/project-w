using Godot;
using System;

// 에테르 분출구나 떨어진 가스통 하나. 가스 양·예고·제거는 모두 서버 메시지(ETHER, ETHER_REMOVE)로만 바뀐다.
// 분출구 모양은 previews/EtherVents.gd 그림을 따른다: 황동·주철 테 안쪽의 민트색 고리가 가스가 있을 때만 빛나고 증기가 솟는다.
public partial class EtherSourceView : Node3D
{
    public EtherSnapshot Snapshot { get; private set; }
    public bool Available => Snapshot.Id != 0 && (Snapshot.HasGas || Snapshot.Warned(_tick));
    private uint _tick;
    private bool _built;
    private Area3D _pick;
    private Label3D _label;
    private MeshInstance3D _vapour, _warning;
    private Node3D _canister;
    private StandardMaterial3D _glowMaterial, _warningMaterial;
    private readonly System.Collections.Generic.List<MeshInstance3D> _glowParts = new();
    private double _time;

    public static readonly Color Mint = new("55ffdb");
    private static readonly Color Iron = new("373735"), Brass = new("c08b4f"), Copper = new("8b5130"), Dark = new("151e20");

    public void Apply(EtherSnapshot snapshot, uint tick)
    {
        Snapshot = snapshot; _tick = tick;
        Position = snapshot.Position;
        if (_built) Refresh();
    }

    public void SetTick(uint tick)
    {
        _tick = tick;
        if (_built && (Snapshot.NextTick != 0 || _label.Visible)) Refresh();
    }

    public override void _Ready()
    {
        _glowMaterial = Metal(Mint);
        _glowMaterial.EmissionEnabled = true;
        _glowMaterial.Emission = Mint;
        _glowMaterial.EmissionEnergyMultiplier = 1.7f;
        if (Snapshot.Canister) BuildCanister(); else BuildVent();
        _warningMaterial = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = Mint, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        float ring = Snapshot.Canister ? .5f : 1.35f;
        _warning = new MeshInstance3D { Name = "Warning", Mesh = new TorusMesh { InnerRadius = ring, OuterRadius = ring + .14f, Rings = 48 },
            MaterialOverride = _warningMaterial, Position = new Vector3(0, .06f, 0), Scale = new Vector3(1, .05f, 1),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        AddChild(_warning);
        _label = new Label3D { FontSize = 26, PixelSize = .014f, OutlineSize = 6, Shaded = false, NoDepthTest = true,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Modulate = new Color("b8fff0"),
            Position = new Vector3(0, Snapshot.Canister ? 1.1f : 1.6f, 0), OutlineModulate = new Color("151821") };
        AddChild(_label);
        float radius = Snapshot.Canister ? .55f : 1.15f;
        _pick = new Area3D { Name = "Pick", CollisionMask = 0, Monitoring = false, Monitorable = false, InputRayPickable = false };
        _pick.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = radius, Height = 1.2f }, Position = new Vector3(0, .6f, 0) });
        AddChild(_pick);
        _built = true;
        Refresh();
    }

    public void Deactivate() { Snapshot = default; Hide(); if (_built) Refresh(); }

    public override void _Process(double delta)
    {
        _time += delta;
        if (_warning?.Visible == true)
            _warningMaterial.AlbedoColor = Mint with { A = .45f + .4f * (float)Math.Sin(_time * 6) };
        if (_canister != null) _canister.Rotation = new Vector3(0, (float)_time * .8f, 0);
    }

    private void Refresh()
    {
        bool gas = Snapshot.HasGas, warned = Snapshot.Warned(_tick);
        _pick.CollisionLayer = Available ? TributeEventView.PickLayer : 0;
        foreach (var part in _glowParts) part.MaterialOverride = gas ? _glowMaterial : part.GetMeta("idle").As<StandardMaterial3D>();
        if (_vapour != null) _vapour.Visible = gas;
        _warning.Visible = warned;
        _label.Visible = gas || warned;
        _label.Text = Snapshot.Canister ? Lang.F("가스통 · 에테르 {0}", Snapshot.Amount)
            : warned && !gas ? Lang.F("에테르 분출 · {0:0}초", Math.Ceiling(Snapshot.SecondsUntilEruption(_tick)))
            : warned ? Lang.F("에테르 {0} · {1:0}초 뒤 더 솟음", Snapshot.Amount, Math.Ceiling(Snapshot.SecondsUntilEruption(_tick)))
            : Lang.F("에테르 {0}", Snapshot.Amount);
    }

    private void BuildVent()
    {
        var root = new Node3D { Name = "Vent" };
        AddChild(root);
        Disk(root, 1.13f, .04f, .07f, Dark);
        Disk(root, 1.06f, .095f, .07f, Brass);
        Disk(root, .97f, .15f, .08f, Iron);
        Glow(Disk(root, .84f, .20f, .05f, Copper));
        Disk(root, .70f, .25f, .08f, Dark);
        Disk(root, .55f, .31f, .08f, Brass);
        Glow(Disk(root, .44f, .36f, .06f, Dark));
        for (int i = 0; i < 8; i++)
        {
            float a = Mathf.Tau * i / 8;
            var radial = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
            Part(root, new BoxMesh { Size = new Vector3(.22f, .17f, .49f) }, radial * .86f + Vector3.Up * .25f, i % 2 == 1 ? Copper : Iron)
                .Rotation = new Vector3(0, a, 0);
            Part(root, new CylinderMesh { RadialSegments = 6, TopRadius = .074f, BottomRadius = .074f, Height = .065f },
                radial * .96f + Vector3.Up * .36f, Brass);
        }
        for (int i = -2; i <= 2; i++)
            Part(root, new BoxMesh { Size = new Vector3(.085f, .055f, .89f - .07f * i * i) }, new Vector3(i * .16f, .41f, 0), Iron);
        _vapour = new MeshInstance3D { Name = "Vapour", Mesh = new QuadMesh { Size = new Vector2(4.2f, 4.3f) },
            MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://events/EtherMist.gdshader") },
            Position = new Vector3(0, 1.65f, -1.72f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        root.AddChild(_vapour);
    }

    // 크루가 떨어뜨린 가스통: 민트색 유리 몸통에 황동 테.
    private void BuildCanister()
    {
        _canister = new Node3D { Name = "Canister" };
        AddChild(_canister);
        Part(_canister, new CylinderMesh { TopRadius = .2f, BottomRadius = .2f, Height = .5f, RadialSegments = 12 },
            new Vector3(0, .3f, 0), Mint).MaterialOverride = _glowMaterial;
        Part(_canister, new CylinderMesh { TopRadius = .23f, BottomRadius = .23f, Height = .07f, RadialSegments = 12 }, new Vector3(0, .07f, 0), Brass);
        Part(_canister, new CylinderMesh { TopRadius = .23f, BottomRadius = .23f, Height = .07f, RadialSegments = 12 }, new Vector3(0, .55f, 0), Brass);
        Part(_canister, new CylinderMesh { TopRadius = .06f, BottomRadius = .08f, Height = .12f, RadialSegments = 8 }, new Vector3(0, .64f, 0), Iron);
    }

    private void Glow(MeshInstance3D part)
    {
        part.SetMeta("idle", part.MaterialOverride);
        _glowParts.Add(part);
    }

    private static MeshInstance3D Disk(Node3D parent, float radius, float y, float depth, Color color) =>
        Part(parent, new CylinderMesh { TopRadius = radius, BottomRadius = radius + .025f, Height = depth, RadialSegments = 32 },
            Vector3.Up * y, color);

    private static MeshInstance3D Part(Node3D parent, PrimitiveMesh mesh, Vector3 position, Color color)
    {
        var node = new MeshInstance3D { Mesh = mesh, MaterialOverride = Metal(color), Position = position };
        parent.AddChild(node);
        return node;
    }

    private static StandardMaterial3D Metal(Color color) => new() { AlbedoColor = color, Metallic = .68f, Roughness = .58f };
}
