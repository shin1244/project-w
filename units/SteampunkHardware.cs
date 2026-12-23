using Godot;
using System;
using System.Collections.Generic;

// Shared procedural steampunk hardware meshes (spoked brass flywheel-gears, Watt centrifugal steam governors,
// firebox ember glow boxes, and rising white steam plumes) for Tier 1 external-combustion walkers.
// Meshes and base materials are cached statically so adding moving brass clockwork adds minimal draw cost.
public static class SteampunkHardware
{
    private static readonly Dictionary<string, ArrayMesh> GearCache = new();
    private static ArrayMesh _governorMesh;
    private static StandardMaterial3D _brassMat, _ironMat, _steamMat;
    private static Gradient _steamRamp;
    private static Curve _steamCurve;

    public static StandardMaterial3D BrassMaterial => _brassMat ??= new StandardMaterial3D
    {
        AlbedoColor = new Color("c48f45"),
        Metallic = .80f,
        Roughness = .48f
    };

    public static StandardMaterial3D IronMaterial => _ironMat ??= new StandardMaterial3D
    {
        AlbedoColor = new Color("3c3f46"),
        Metallic = .76f,
        Roughness = .62f
    };

    public static Node3D CreateSpokedGear(string name, float radius, float width, int teeth = 12, int spokes = 4, bool axisX = true)
    {
        string key = $"{radius:F3}_{width:F3}_{teeth}_{spokes}_{axisX}";
        if (!GearCache.TryGetValue(key, out ArrayMesh mesh))
            GearCache[key] = mesh = BuildSpokedGearMesh(radius, width, teeth, spokes, axisX);
        var node = new Node3D { Name = name };
        node.AddChild(new MeshInstance3D { Name = name + "Mesh", Mesh = mesh });
        return node;
    }

    public static Node3D CreateSteamGovernor(string name, float scale = 1f)
    {
        _governorMesh ??= BuildGovernorMesh();
        var node = new Node3D { Name = name, Scale = Vector3.One * scale };
        node.AddChild(new MeshInstance3D { Name = name + "Mesh", Mesh = _governorMesh });
        return node;
    }

    public static (MeshInstance3D Mesh, StandardMaterial3D Material) CreateFireboxCore(string name, Vector3 size)
    {
        var material = new StandardMaterial3D
        {
            AlbedoColor = new Color("ff8a3d"),
            EmissionEnabled = true,
            Emission = new Color("ff7626"),
            EmissionEnergyMultiplier = 1.45f,
            Roughness = .4f
        };
        var mesh = new MeshInstance3D
        {
            Name = name,
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        return (mesh, material);
    }

    public static CpuParticles3D CreateSteamPlume(string name, Vector3 origin, int amount = 14, float quadSize = .42f, float minSpeed = .75f, float maxSpeed = 1.35f)
    {
        if (_steamMat == null)
        {
            var falloff = new GradientTexture2D
            {
                Fill = GradientTexture2D.FillEnum.Radial,
                FillFrom = new Vector2(.5f, .5f),
                FillTo = new Vector2(1, .5f),
                Gradient = new Gradient { Colors = new[] { Colors.White, new Color(1, 1, 1, 0) } }
            };
            _steamMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                VertexColorUseAsAlbedo = true,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                BillboardKeepScale = true,
                AlbedoTexture = falloff
            };
        }
        if (_steamRamp == null)
        {
            _steamRamp = new Gradient();
            _steamRamp.SetColor(0, new Color(.92f, .94f, .90f, .62f));
            _steamRamp.SetColor(1, new Color(.92f, .94f, .90f, 0));
        }
        if (_steamCurve == null)
        {
            _steamCurve = new Curve { MaxValue = 2 };
            _steamCurve.AddPoint(new Vector2(0, .45f));
            _steamCurve.AddPoint(new Vector2(1, 1.65f));
        }
        return new CpuParticles3D
        {
            Name = name,
            Position = origin,
            Amount = amount,
            Lifetime = 1.35f,
            OneShot = false,
            Emitting = true,
            LocalCoords = false,
            Direction = new Vector3(.15f, 1, .2f),
            Spread = 18,
            Gravity = new Vector3(.12f, .35f, .08f),
            InitialVelocityMin = minSpeed,
            InitialVelocityMax = maxSpeed,
            DampingMin = .9f,
            DampingMax = 1.6f,
            ScaleAmountMin = .55f,
            ScaleAmountMax = 1.1f,
            ScaleAmountCurve = _steamCurve,
            ColorRamp = _steamRamp,
            Mesh = new QuadMesh { Size = new Vector2(quadSize, quadSize), Material = _steamMat },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
    }

    private static ArrayMesh BuildSpokedGearMesh(float radius, float width, int teeth, int spokes, bool axisX)
    {
        var brass = new SurfaceTool();
        var iron = new SurfaceTool();
        brass.Begin(Mesh.PrimitiveType.Triangles);
        iron.Begin(Mesh.PrimitiveType.Triangles);

        Basis orient = axisX ? new Basis(Vector3.Back, Mathf.Pi * .5f) : Basis.Identity;
        // Outer brass rim ring made of overlapping beveled ring segments
        int rimSegs = Math.Max(12, teeth);
        float rimR = radius * .76f;
        float rimThick = radius * .17f;
        float segLen = Mathf.Tau * rimR / rimSegs * 1.12f;
        for (int i = 0; i < rimSegs; i++)
        {
            float a = i * Mathf.Tau / rimSegs;
            var t = new Transform3D(orient * new Basis(Vector3.Up, a), orient * new Vector3(Mathf.Cos(a) * rimR, 0, -Mathf.Sin(a) * rimR));
            AddBox(brass, t, new Vector3(rimThick, width, segLen));
        }
        // Prominent chunky outer gear teeth
        float toothW = Mathf.Max(.036f, Mathf.Tau * radius / teeth * .44f);
        float toothR = radius * .24f;
        for (int i = 0; i < teeth; i++)
        {
            float a = i * Mathf.Tau / teeth;
            var t = new Transform3D(orient * new Basis(Vector3.Up, a), orient * new Vector3(Mathf.Cos(a) * radius * .90f, 0, -Mathf.Sin(a) * radius * .90f));
            AddBox(brass, t, new Vector3(toothR, width * .86f, toothW));
        }
        // Central brass cap
        AddCylinder(brass, new Transform3D(orient, Vector3.Zero), radius * .17f, width * 1.38f, 8);
        // Cast-iron hub & spokes for dark/brass contrast while spinning
        AddCylinder(iron, new Transform3D(orient, Vector3.Zero), radius * .30f, width * 1.14f, 10);
        float spokeW = Mathf.Max(.034f, radius * .16f);
        for (int i = 0; i < spokes; i++)
        {
            float a = i * Mathf.Tau / spokes;
            var t = new Transform3D(orient * new Basis(Vector3.Up, a), orient * new Vector3(Mathf.Cos(a) * radius * .42f, 0, -Mathf.Sin(a) * radius * .42f));
            AddBox(iron, t, new Vector3(radius * .58f, width * .54f, spokeW));
        }

        var mesh = new ArrayMesh();
        brass.Commit(mesh);
        mesh.SurfaceSetMaterial(0, BrassMaterial);
        iron.Commit(mesh);
        mesh.SurfaceSetMaterial(1, IronMaterial);
        return mesh;
    }

    private static ArrayMesh BuildGovernorMesh()
    {
        var brass = new SurfaceTool();
        var iron = new SurfaceTool();
        brass.Begin(Mesh.PrimitiveType.Triangles);
        iron.Begin(Mesh.PrimitiveType.Triangles);

        // Cast-iron mounting flange & vertical spindle
        AddCylinder(iron, new Transform3D(Basis.Identity, new Vector3(0, .04f, 0)), .14f, .08f, 10);
        AddCylinder(iron, new Transform3D(Basis.Identity, new Vector3(0, .28f, 0)), .042f, .44f, 8);
        // Brass top cap & sliding steam collar
        AddCylinder(brass, new Transform3D(Basis.Identity, new Vector3(0, .50f, 0)), .085f, .07f, 10);
        AddCylinder(brass, new Transform3D(Basis.Identity, new Vector3(0, .18f, 0)), .09f, .06f, 10);
        // Twin angled flyball linkage arms & heavy brass governor spheres
        for (int s = -1; s <= 1; s += 2)
        {
            var upperArm = new Transform3D(new Basis(Vector3.Back, s * .56f), new Vector3(s * .10f, .39f, 0));
            AddBox(iron, upperArm, new Vector3(.032f, .24f, .032f));
            var lowerArm = new Transform3D(new Basis(Vector3.Back, -s * .56f), new Vector3(s * .10f, .24f, 0));
            AddBox(iron, lowerArm, new Vector3(.028f, .20f, .028f));
            AddSphere(brass, new Vector3(s * .21f, .31f, 0), .088f);
        }

        var mesh = new ArrayMesh();
        brass.Commit(mesh);
        mesh.SurfaceSetMaterial(0, BrassMaterial);
        iron.Commit(mesh);
        mesh.SurfaceSetMaterial(1, IronMaterial);
        return mesh;
    }

    private static void AddBox(SurfaceTool st, Transform3D xform, Vector3 size) =>
        st.AppendFrom(new BoxMesh { Size = size }, 0, xform);

    private static void AddCylinder(SurfaceTool st, Transform3D xform, float radius, float height, int sides) =>
        st.AppendFrom(new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = height, RadialSegments = sides, Rings = 1 }, 0, xform);

    private static void AddSphere(SurfaceTool st, Vector3 center, float radius) =>
        st.AppendFrom(new SphereMesh { Radius = radius, Height = radius * 2, RadialSegments = 10, Rings = 6 }, 0, new Transform3D(Basis.Identity, center));
}
