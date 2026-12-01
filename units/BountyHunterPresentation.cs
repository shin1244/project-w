using Godot;

// 현상금 사냥꾼(서버 타입 203, 코드 이름 HeroRanger). 공압사수 모델에 긴 총열, 결정 조준경,
// 챙 넓은 모자, 금박 현상금 명판만 덧붙여 모델링을 최소화한다. 스킬 연출은 서버가 승인한 SKILL로만 재생한다.
public partial class BountyHunterPresentation : Node3D, ISkillPresentation
{
    private const string Brass = "b98a3e", Gold = "e5bc69", Leather = "3b2a20", Iron = "4a4c50", Crystal = "53e0c8";
    private Unit _unit;
    private Node3D _muzzle;
    private MeshInstance3D _ring, _flash;
    private float _ringTime, _flashTime;
    private Color _ringColor;

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        var rig = _unit.GetNode<Node3D>("Visual/Rig");
        var rifle = rig.GetNode<Node3D>("Rifle");
        _muzzle = rifle.GetNode<Node3D>("Muzzle");

        // Long barrel past the old muzzle; the muzzle marker moves to its tip so pellets leave from there.
        Part(rifle, new CylinderMesh { TopRadius = .035f, BottomRadius = .045f, Height = .7f }, Iron, .8f,
            new Vector3(0, .1f, -1.62f), new Vector3(Mathf.Pi / 2, 0, 0));
        Part(rifle, new CylinderMesh { TopRadius = .06f, BottomRadius = .06f, Height = .08f }, Brass, .9f,
            new Vector3(0, .1f, -1.96f), new Vector3(Mathf.Pi / 2, 0, 0));
        _muzzle.Position = new Vector3(0, .1f, -2.0f);
        // Brass scope with a crystal lens: the device-held magic of the art direction.
        Part(rifle, new CylinderMesh { TopRadius = .045f, BottomRadius = .045f, Height = .42f }, Brass, .9f,
            new Vector3(0, .24f, -.55f), new Vector3(Mathf.Pi / 2, 0, 0));
        Part(rifle, new SphereMesh { Radius = .05f, Height = .1f }, Crystal, 0, new Vector3(0, .24f, -.77f), Vector3.Zero, true);

        var head = rig.GetNode<Node3D>("Head");
        Part(head, new CylinderMesh { TopRadius = .36f, BottomRadius = .36f, Height = .035f }, Leather, 0, new Vector3(0, .2f, 0), Vector3.Zero);
        Part(head, new CylinderMesh { TopRadius = .17f, BottomRadius = .2f, Height = .2f }, Leather, 0, new Vector3(0, .31f, 0), Vector3.Zero);
        Part(head, new CylinderMesh { TopRadius = .205f, BottomRadius = .205f, Height = .04f }, Gold, .9f, new Vector3(0, .23f, 0), Vector3.Zero);
        // Gilded bounty plate on the chest: the noble house pays per head.
        Part(rig.GetNode<Node3D>("Body"), new BoxMesh { Size = new Vector3(.2f, .14f, .03f) }, Gold, .9f, new Vector3(-.14f, .55f, -.27f), Vector3.Zero);

        _ring = new MeshInstance3D { Name = "SkillRing", Visible = false, Position = new Vector3(0, .07f, 0),
            Mesh = new TorusMesh { InnerRadius = .95f, OuterRadius = 1.05f, Rings = 40, RingSegments = 6 },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha } };
        AddChild(_ring);
        _flash = new MeshInstance3D { Name = "MuzzleSteam", Visible = false, Mesh = new SphereMesh { Radius = .22f, Height = .44f },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha } };
        _muzzle.AddChild(_flash);
    }

    private static void Part(Node3D parent, Mesh mesh, string color, float metallic, Vector3 position, Vector3 rotation, bool glow = false)
    {
        var material = new StandardMaterial3D { AlbedoColor = new Color(color), Metallic = metallic, Roughness = metallic > 0 ? .3f : .85f };
        if (glow) { material.EmissionEnabled = true; material.Emission = new Color(color); material.EmissionEnergyMultiplier = 1.6f; }
        parent.AddChild(new MeshInstance3D { Mesh = mesh, Position = position, Rotation = rotation, MaterialOverride = material });
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _ringTime = Mathf.Max(0, _ringTime - dt);
        _flashTime = Mathf.Max(0, _flashTime - dt);
        _ring.Visible = !_unit.IsDying && _ringTime > 0;
        _flash.Visible = !_unit.IsDying && _flashTime > 0;
        if (_ring.Visible)
        {
            float t = 1 - _ringTime / .5f;
            _ring.Scale = Vector3.One * (.6f + t * 1.6f);
            ((StandardMaterial3D)_ring.MaterialOverride).AlbedoColor = _ringColor with { A = 1 - t };
        }
        if (_flash.Visible)
        {
            float t = 1 - _flashTime / .35f;
            _flash.Scale = Vector3.One * (.5f + t * 1.5f);
            ((StandardMaterial3D)_flash.MaterialOverride).AlbedoColor = new Color(.92f, .9f, .86f, .8f * (1 - t));
        }
    }

    // Q·R: muzzle steam. W: pale exhaust ring at the feet. E: soot-orange ring.
    public void PlaySkill(int slot, bool empowered = false)
    {
        if (slot is 0 or 3) _flashTime = .35f;
        if (slot is 1 or 2 or 3)
        {
            _ringTime = .5f;
            _ringColor = slot switch { 1 => new Color("d8e2e0"), 2 => new Color("e08a3c"), _ => new Color(Gold) };
        }
    }
}
