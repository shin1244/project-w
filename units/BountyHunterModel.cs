using Godot;

// 현상금 사냥꾼 고유 모델. 인간형 NailerRig 뼈대(팔·다리·총·호스 위치)를 그대로 써서 PneumaticRifleAnimation이
// 움직이고, 원본 몸·머리·팔다리 메시는 숨긴 뒤 긴 기름 가죽 외투, 진영색 조끼와 얼굴 수건,
// 챙 넓은 모자, 탄띠, 금박 현상금 명판, 등의 압축 공기통, 결정 조준경을 단 긴 총을 덧붙인다.
// Visual 아래에 두어 초상화 굽기에도 들어가고, Unit._Ready보다 먼저 만들어져 TeamMaterials가 진영색 천을 찾는다.
public partial class BountyHunterModel : Node3D
{
    private static readonly StandardMaterial3D Coat = Mat("4a3628"), CoatDark = Mat("2a1f19"),
        Lining = Mat("5a3f2c"), Ash = Mat("7d7a74"), Trouser = Mat("33343a"), Boot = Mat("241b16"),
        Skin = Mat("b98663"), Eye = Mat("15171a"), Hat = Mat("2f2621"), Brass = Mat("b98a3e", .7f),
        Gold = Mat("e5bc69", .8f), Iron = Mat("4a4c50", .7f), Copper = Mat("a8653b", .6f),
        Paper = Mat("d9cba6"), Team = Mat("7798b3", 0, "team_cloth"),
        Crystal = Glow("53e0c8");

    public override void _Ready()
    {
        var rig = GetParent().GetNode<Node3D>("Rig");
        foreach (string path in new[] { "Body/Mesh", "Head/Mesh", "LeftLeg/Mesh", "RightLeg/Mesh",
                     "LeftArm/Mesh", "LeftArm/Elbow/Mesh", "RightArm/Mesh", "RightArm/Elbow/Mesh" })
            rig.GetNode<Node3D>(path).Visible = false;

        BuildBody(rig.GetNode<Node3D>("Body"));
        BuildHead(rig.GetNode<Node3D>("Head"));
        foreach (string side in new[] { "Left", "Right" })
        {
            BuildLeg(rig.GetNode<Node3D>(side + "Leg"));
            BuildArm(rig.GetNode<Node3D>(side + "Arm"));
        }
        BuildRifle(rig.GetNode<Node3D>("Rifle"));
    }

    private static void BuildBody(Node3D body)
    {
        // Team vest shows through the open front of the coat.
        Box(body, "Vest", new Vector3(.46f, .6f, .34f), new Vector3(0, .36f, 0), Team);
        for (int side = -1; side <= 1; side += 2)
        {
            string s = side < 0 ? "Left" : "Right";
            Box(body, s + "CoatChest", new Vector3(.17f, .66f, .42f), new Vector3(side * .2f, .37f, .02f), Coat);
            Box(body, s + "Lapel", new Vector3(.06f, .4f, .03f), new Vector3(side * .135f, .46f, -.2f), Lining, new Vector3(0, 0, side * -.22f));
            Box(body, s + "Collar", new Vector3(.12f, .2f, .3f), new Vector3(side * .2f, .74f, .04f), CoatDark, new Vector3(0, 0, side * .3f));
            // Long split skirt down to the shins; the side slits leave room for the legs to swing.
            Box(body, s + "SkirtFront", new Vector3(.25f, .72f, .06f), new Vector3(side * .17f, -.38f, -.21f), Coat, new Vector3(-.1f, 0, side * .08f));
            Box(body, s + "SkirtSide", new Vector3(.06f, .74f, .38f), new Vector3(side * .32f, -.38f, .01f), Coat, new Vector3(0, 0, side * .1f));
            Box(body, s + "HemAshFront", new Vector3(.26f, .08f, .065f), new Vector3(side * .19f, -.72f, -.245f), Ash, new Vector3(-.1f, 0, side * .08f));
            Box(body, s + "HemAshSide", new Vector3(.065f, .08f, .39f), new Vector3(side * .355f, -.73f, .01f), Ash, new Vector3(0, 0, side * .1f));
            Box(body, s + "Pocket", new Vector3(.17f, .13f, .03f), new Vector3(side * .17f, -.15f, -.25f), CoatDark, new Vector3(-.1f, 0, 0));
        }
        Box(body, "SkirtBack", new Vector3(.6f, .76f, .06f), new Vector3(0, -.38f, .22f), Coat, new Vector3(.1f, 0, 0));
        Box(body, "HemAshBack", new Vector3(.61f, .08f, .065f), new Vector3(0, -.74f, .26f), Ash, new Vector3(.1f, 0, 0));
        // Short shoulder cape of the duster.
        Add(body, "Cape", new CylinderMesh { TopRadius = .27f, BottomRadius = .43f, Height = .26f, RadialSegments = 8 },
            new Vector3(0, .6f, .02f), Coat);
        Box(body, "Belt", new Vector3(.62f, .09f, .44f), new Vector3(0, .02f, 0), CoatDark);
        Box(body, "Buckle", new Vector3(.11f, .09f, .03f), new Vector3(0, .02f, -.23f), Brass);
        // Bandolier across the chest with brass cartridges.
        var strap = Box(body, "Bandolier", new Vector3(.08f, .88f, .04f), new Vector3(.02f, .36f, -.215f), CoatDark, new Vector3(0, 0, .62f));
        for (int i = 0; i < 6; i++)
            Box(strap, "Shell" + i, new Vector3(.045f, .035f, .03f), new Vector3(0, -.3f + i * .12f, -.025f), Brass);
        Box(body, "BountyPlate", new Vector3(.17f, .12f, .03f), new Vector3(-.17f, .5f, -.235f), Gold);
        // Rolled wanted posters tucked into the belt on the hip.
        Add(body, "Posters", new CylinderMesh { TopRadius = .045f, BottomRadius = .045f, Height = .3f, RadialSegments = 6 },
            new Vector3(-.34f, -.02f, -.08f), Paper, new Vector3(0, 0, .35f));
        Box(body, "Holster", new Vector3(.1f, .24f, .16f), new Vector3(.34f, -.12f, -.04f), CoatDark);
        // Compressed-air bottle on the back where the hose leaves (HoseTankExit).
        Add(body, "AirBottle", new CylinderMesh { TopRadius = .11f, BottomRadius = .11f, Height = .6f, RadialSegments = 10 },
            new Vector3(.2f, .45f, .32f), Copper);
        Add(body, "AirCap", new SphereMesh { Radius = .11f, Height = .11f, IsHemisphere = true, RadialSegments = 10, Rings = 3 },
            new Vector3(.2f, .75f, .32f), Copper);
        Add(body, "AirBand", new CylinderMesh { TopRadius = .118f, BottomRadius = .118f, Height = .04f, RadialSegments = 10 },
            new Vector3(.2f, .3f, .32f), Brass);
        Add(body, "AirValve", new CylinderMesh { TopRadius = .03f, BottomRadius = .03f, Height = .1f, RadialSegments = 6 },
            new Vector3(.2f, .83f, .32f), Brass);
        Box(body, "BedRoll", new Vector3(.5f, .14f, .14f), new Vector3(-.05f, .08f, .3f), Lining);
    }

    private static void BuildHead(Node3D head)
    {
        Box(head, "Face", new Vector3(.28f, .3f, .28f), new Vector3(0, .02f, 0), Skin);
        Box(head, "EyeShade", new Vector3(.24f, .045f, .02f), new Vector3(0, .07f, -.142f), Eye);
        // Team bandana over the nose and mouth, knotted at the back.
        Box(head, "Bandana", new Vector3(.31f, .14f, .31f), new Vector3(0, -.06f, 0), Team);
        Box(head, "BandanaPoint", new Vector3(.16f, .12f, .03f), new Vector3(0, -.15f, -.15f), Team, new Vector3(0, 0, .785f));
        Box(head, "BandanaKnot", new Vector3(.08f, .16f, .04f), new Vector3(.03f, -.12f, .17f), Team, new Vector3(.2f, 0, .2f));
        // Wide flat brim pulled low, with a brass band.
        var hat = new Node3D { Name = "Hat", Position = new Vector3(0, .17f, 0), Rotation = new Vector3(.08f, 0, -.06f) };
        head.AddChild(hat);
        Add(hat, "Brim", new CylinderMesh { TopRadius = .44f, BottomRadius = .44f, Height = .035f, RadialSegments = 14 }, Vector3.Zero, Hat);
        Add(hat, "Crown", new CylinderMesh { TopRadius = .16f, BottomRadius = .2f, Height = .2f, RadialSegments = 10 }, new Vector3(0, .11f, 0), Hat);
        Box(hat, "Crease", new Vector3(.05f, .03f, .3f), new Vector3(0, .215f, 0), CoatDark);
        Add(hat, "HatBand", new CylinderMesh { TopRadius = .205f, BottomRadius = .205f, Height = .04f, RadialSegments = 10 }, new Vector3(0, .04f, 0), Brass);
    }

    private static void BuildLeg(Node3D leg)
    {
        Add(leg, "Trouser", new CylinderMesh { TopRadius = .13f, BottomRadius = .11f, Height = .55f, RadialSegments = 8 }, new Vector3(0, -.27f, 0), Trouser);
        Add(leg, "TallBoot", new CylinderMesh { TopRadius = .14f, BottomRadius = .13f, Height = .44f, RadialSegments = 8 }, new Vector3(0, -.74f, .01f), Boot);
        Box(leg, "Toe", new Vector3(.22f, .12f, .36f), new Vector3(0, -.92f, -.07f), Boot);
        Box(leg, "Sole", new Vector3(.24f, .05f, .4f), new Vector3(0, -.99f, -.06f), CoatDark);
        Box(leg, "BootAsh", new Vector3(.245f, .05f, .2f), new Vector3(0, -.95f, -.17f), Ash);
        Add(leg, "Spur", new CylinderMesh { TopRadius = .045f, BottomRadius = .045f, Height = .02f, RadialSegments = 8 },
            new Vector3(0, -.94f, .17f), Brass, new Vector3(0, 0, Mathf.Pi / 2));
    }

    private static void BuildArm(Node3D arm)
    {
        Add(arm, "Sleeve", new CylinderMesh { TopRadius = .12f, BottomRadius = .1f, Height = .45f, RadialSegments = 8 }, new Vector3(0, -.2f, 0), Coat);
        var elbow = arm.GetNode<Node3D>("Elbow");
        Add(elbow, "Forearm", new CylinderMesh { TopRadius = .1f, BottomRadius = .095f, Height = .36f, RadialSegments = 8 }, new Vector3(0, -.17f, 0), Coat);
        Add(elbow, "Cuff", new CylinderMesh { TopRadius = .115f, BottomRadius = .115f, Height = .08f, RadialSegments = 8 }, new Vector3(0, -.34f, 0), Lining);
        Box(elbow, "Glove", new Vector3(.15f, .16f, .17f), new Vector3(0, -.45f, 0), CoatDark);
    }

    private static void BuildRifle(Node3D rifle)
    {
        // Long barrel past the old muzzle; the muzzle marker moves to its tip so pellets leave from there.
        Add(rifle, "LongBarrel", new CylinderMesh { TopRadius = .035f, BottomRadius = .045f, Height = .7f }, new Vector3(0, .1f, -1.62f), Iron, new Vector3(Mathf.Pi / 2, 0, 0));
        Add(rifle, "MuzzleRing", new CylinderMesh { TopRadius = .06f, BottomRadius = .06f, Height = .08f }, new Vector3(0, .1f, -1.96f), Brass, new Vector3(Mathf.Pi / 2, 0, 0));
        rifle.GetNode<Node3D>("Muzzle").Position = new Vector3(0, .1f, -2.0f);
        // Brass scope with a crystal lens: the device-held magic of the art direction.
        Add(rifle, "Scope", new CylinderMesh { TopRadius = .045f, BottomRadius = .045f, Height = .42f }, new Vector3(0, .24f, -.55f), Brass, new Vector3(Mathf.Pi / 2, 0, 0));
        Add(rifle, "Lens", new SphereMesh { Radius = .05f, Height = .1f }, new Vector3(0, .24f, -.77f), Crystal);
    }

    private static MeshInstance3D Box(Node3D parent, string name, Vector3 size, Vector3 position, Material material, Vector3 rotation = default)
        => Add(parent, name, new BoxMesh { Size = size }, position, material, rotation);

    private static MeshInstance3D Add(Node3D parent, string name, PrimitiveMesh mesh, Vector3 position, Material material, Vector3 rotation = default)
    {
        mesh.Material = material;
        var instance = new MeshInstance3D { Name = name, Mesh = mesh, Position = position, Rotation = rotation };
        parent.AddChild(instance);
        return instance;
    }

    private static StandardMaterial3D Mat(string color, float metallic = 0, string name = "")
        => new() { AlbedoColor = new Color(color), Metallic = metallic, Roughness = metallic > 0 ? .35f : .88f, ResourceName = name };

    private static StandardMaterial3D Glow(string color) => new()
    {
        AlbedoColor = new Color(color), EmissionEnabled = true, Emission = new Color(color), EmissionEnergyMultiplier = 1.6f
    };
}
