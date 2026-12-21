using Godot;

// 현상금 사냥꾼(서버 타입 203, 코드 이름 PilotRanger)의 스킬 연출. 모델은 BountyHunterModel이 만든다.
// 스킬 연출은 서버가 승인한 SKILL로만 재생한다.
public partial class BountyHunterPresentation : Node3D, ISkillPresentation
{
    private const string Gold = "e5bc69";
    private Unit _unit;
    private Node3D _muzzle;
    private MeshInstance3D _ring, _flash;
    private float _ringTime, _flashTime;
    private Color _ringColor;

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        var rig = _unit.GetNode<Node3D>("Visual/Rig");
        _muzzle = rig.GetNode<Node3D>("Rifle/Muzzle");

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
