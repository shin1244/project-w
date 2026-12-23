using Godot;

// 헤비가 함께 쓰는 증기·매연·먼지·파편. 언제 내는지는 유닛마다의 Rig가 정한다.
public static class SteamEffects
{
    private static Gradient _dustRamp, _sootRamp;

    public static void Burst(CpuParticles3D particles)
    {
        particles.Restart();
        particles.Emitting = true;
    }

    public static CpuParticles3D Steam(Node3D parent, Vector3 at, Vector3 direction, int amount, float size, float slow, float fast)
    {
        CpuParticles3D steam = SteampunkHardware.CreateSteamPlume("Steam", at, amount, size, slow, fast);
        steam.Direction = direction.Normalized();
        steam.Spread = 14;
        steam.Lifetime = .85f;
        steam.DampingMin = 3.2f;
        steam.DampingMax = 5;
        steam.Gravity = new Vector3(.1f, 1.1f, 0);
        steam.ScaleAmountMin = .7f;
        steam.ScaleAmountMax = 1.5f;
        steam.Emitting = false;
        parent.AddChild(steam, true);
        return steam;
    }

    // 디젤 굴뚝의 검은 매연.
    public static CpuParticles3D Soot(Node3D parent, Vector3 at, int amount, float size, float slow, float fast)
    {
        if (_sootRamp == null)
        {
            _sootRamp = new Gradient();
            _sootRamp.SetColor(0, new Color(.02f, .019f, .018f, 1));
            _sootRamp.SetColor(1, new Color(.07f, .066f, .062f, 0));
        }
        CpuParticles3D soot = SteampunkHardware.CreateSteamPlume("Soot", at, amount, size, slow, fast);
        soot.ColorRamp = _sootRamp;
        soot.Lifetime = 1.6f;
        soot.Emitting = false;
        parent.AddChild(soot, true);
        return soot;
    }

    // 한 번에 터지는 증기.
    public static CpuParticles3D Blast(Node3D parent, Vector3 at, Vector3 direction, int amount, float size, float slow, float fast)
    {
        CpuParticles3D blast = Steam(parent, at, direction, amount, size, slow, fast);
        blast.OneShot = true;
        blast.Explosiveness = .92f;
        blast.Spread = 20;
        return blast;
    }

    // 몸 아래에서 사방으로 낮게 퍼지는 증기.
    public static CpuParticles3D Skirt(Node3D parent, float height, int amount, float size, float slow, float fast)
    {
        CpuParticles3D skirt = Blast(parent, new Vector3(0, height, 0), Vector3.Right, amount, size, slow, fast);
        skirt.Spread = 180;
        skirt.Flatness = .93f;
        skirt.Lifetime = 1.05f;
        skirt.Gravity = new Vector3(0, .7f, 0);
        return skirt;
    }

    public static CpuParticles3D Dust(Node3D parent, int amount, float size, float slow = 1.6f, float fast = 3.2f)
    {
        if (_dustRamp == null)
        {
            _dustRamp = new Gradient();
            _dustRamp.SetColor(0, new Color("cdb88e", .6f));
            _dustRamp.SetColor(1, new Color("cdb88e", 0));
        }
        CpuParticles3D dust = SteampunkHardware.CreateSteamPlume("Dust", Vector3.Zero, amount, size, slow, fast);
        dust.ColorRamp = _dustRamp;
        dust.Direction = Vector3.Up;
        dust.Spread = 88;
        dust.Lifetime = .8f;
        dust.OneShot = true;
        dust.Explosiveness = .95f;
        dust.Gravity = new Vector3(0, -.5f, 0);
        dust.DampingMin = 2.5f;
        dust.DampingMax = 4;
        dust.Emitting = false;
        parent.AddChild(dust, true);
        return dust;
    }

    public static CpuParticles3D Chips(Node3D parent, float size, float height, Material material, int amount, float lifetime,
        Vector3 direction, float spread, float slow, float fast, float gravity)
    {
        var chips = new CpuParticles3D
        {
            Name = "Chips", Amount = amount, Lifetime = lifetime, OneShot = true, Explosiveness = 1, Emitting = false, LocalCoords = false,
            Direction = direction, Spread = spread, InitialVelocityMin = slow, InitialVelocityMax = fast,
            Gravity = new Vector3(0, -gravity, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new BoxMesh { Size = new Vector3(size, height, size), Material = material }
        };
        parent.AddChild(chips, true);
        return chips;
    }

    public static StandardMaterial3D Glow(string color) => new()
    {
        AlbedoColor = new Color(color), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha
    };
}
