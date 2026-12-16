using Godot;
using System;

// F6: art for the worker economy. A gathering zone with a drag preview over a forest with a cut clearing,
// a storage zone with wood and oil piles plus one spilled pile, and workers at work.
// Lit and graded like game/Main.tscn and seen from the game camera's angle.
// --capture saves docs/images/worker-economy.png; add --workers for the worker close-up
// (docs/images/worker-model.png).
public partial class WorkerEconomyPreview : Node3D
{
    private static readonly string[] TreeScenes = { "Oak", "Pine", "Birch", "Linden" };

    public override async void _Ready()
    {
        string[] args = OS.GetCmdlineUserArgs();
        bool capture = Array.Exists(args, a => a == "--capture");
        bool workers = Array.Exists(args, a => a == "--workers");
        AddLighting();
        AddGrass();
        if (workers) BuildWorkerLineup();
        else BuildYard();
        GetViewport().Msaa3D = Viewport.Msaa.Msaa4X;

        if (!capture) return;
        for (int i = 0; i < 12; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = GetViewport().GetTexture().GetImage();
        string path = workers ? "res://docs/images/worker-model.png" : "res://docs/images/worker-economy.png";
        Error result = image.SavePng(path);
        GD.Print($"Worker economy art captured: {path} {result}");
        GetTree().Quit(result == Error.Ok ? 0 : 1);
    }

    private void AddLighting()
    {
        var grade = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { new Color(.04f, .035f, .03f), new Color(1f, .96f, .88f) } };
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(.055f, .071f, .074f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(.76f, .83f, .88f), AmbientLightEnergy = .35f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
                AdjustmentEnabled = true, AdjustmentContrast = 1.04f, AdjustmentSaturation = .86f,
                AdjustmentColorCorrection = new GradientTexture1D { Gradient = grade }
            }
        });
        AddChild(new DirectionalLight3D
        {
            Transform = new Transform3D(new Basis(new Vector3(.90044713f, 0, .43496552f), new Vector3(.37729916f, .49757108f, -.7810687f),
                new Vector3(-.21642627f, .8674232f, .44803646f)), Vector3.Zero),
            LightColor = new Color(1f, .92f, .79f), LightEnergy = 1.15f, ShadowEnabled = true, DirectionalShadowMaxDistance = 80
        });
    }

    // The game's own grass: Ground.gdshader with an empty road mask.
    private void AddGrass()
    {
        var empty = Image.CreateEmpty(1, 1, false, Image.Format.Rgba8);
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://maps/materials/Ground.gdshader") };
        material.SetShaderParameter("road_mask", ImageTexture.CreateFromImage(empty));
        material.SetShaderParameter("surface_mask", ImageTexture.CreateFromImage(empty));
        material.SetShaderParameter("map_origin", new Vector2(-50, -50));
        material.SetShaderParameter("map_size", new Vector2(100, 100));
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(100, 100), Material = material } });
    }

    private void BuildYard()
    {
        // Cells span x -14..14, z -9..9 (one metre each).
        var origin = new Vector2(-14, -9);
        var grid = new Vector2I(28, 18);
        var zones = new LoggingZones { Name = "LoggingZones" };
        AddChild(zones);
        zones.Configure(origin, 1f, grid);

        // The gathering zone over the back half, with a drag removing cells beside it.
        for (int x = 2; x < 17; x++)
            for (int z = 1; z < 9; z++)
                zones.SetZone(new Vector2I(x, z), true);
        zones.SetPreview(new Rect2I(17, 1, 6, 5), false);
        // A storage zone at the front right in its own quiet colour (MapWorld's StorageZoneColor), with
        // piles of several sizes and a loose pile spilled on open ground (ResourcePiles).
        var storage = new LoggingZones { Name = "StorageZones", Lift = 0.016f };
        AddChild(storage);
        storage.Configure(origin, 1f, grid);
        storage.SetZoneColor(new Color(0.56f, 0.64f, 0.68f));
        for (int x = 20; x < 28; x++)
            for (int z = 14; z < 18; z++)
                storage.SetZone(new Vector2I(x, z), true);
        var piles = new ResourcePiles { Name = "ResourcePiles" };
        AddChild(piles);
        piles.Configure(origin, 1f, grid);
        piles.Set(901, 0, new Rect2I(20, 14, 2, 2), 100, false);
        piles.Set(902, 0, new Rect2I(22, 14, 2, 2), 60, false);
        piles.Set(903, 2, new Rect2I(24, 14, 2, 2), 100, false);
        piles.Set(904, 0, new Rect2I(20, 16, 2, 2), 25, false);
        piles.Set(905, 2, new Rect2I(26, 16, 2, 2), 35, false);
        piles.Set(906, 0, new Rect2I(11, 15, 1, 1), 40, true);

        uint id = 1;
        var rng = new RandomNumberGenerator { Seed = 41 };
        // Standing forest inside and behind the zone.
        for (int i = 0; i < 18; i++)
        {
            int species = i % 4;
            Vector2 cell = new(rng.RandfRange(2.5f, 22f), rng.RandfRange(-.5f, 4.8f));
            if (cell.X > 2 && cell.X < 13 && cell.Y > 2.5f) continue; // the felled clearing
            AddTree(species, origin + cell, id++);
        }
        // Workers: two felling at the zone's edge, one carrying logs, two hauling to storage.
        AddWorker(origin + new Vector2(14.5f, 5.2f), 1, UnitActivity.Gather, 0, 200, id++);
        AddWorker(origin + new Vector2(16.2f, 3.6f), 1, UnitActivity.Gather, 0, 140, id++);
        AddWorker(origin + new Vector2(5.5f, 12f), 1, UnitActivity.Idle, 5, 270, id++);
        AddWorker(origin + new Vector2(16.5f, 12.4f), 2, UnitActivity.Idle, 5, 90, id++);
        AddWorker(origin + new Vector2(18.5f, 13.6f), 2, UnitActivity.Idle, 0, 250, id++);

        // --look=x,z,size frames a closer view of the same yard.
        Vector3 target = new(0, 0, 1f);
        float size = 19f;
        string look = Array.Find(OS.GetCmdlineUserArgs(), a => a.StartsWith("--look="));
        if (look != null)
        {
            string[] parts = look["--look=".Length..].Split(',');
            target = new Vector3(float.Parse(parts[0]), 0, float.Parse(parts[1]));
            size = float.Parse(parts[2]);
        }
        var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = size, Current = true };
        AddChild(camera);
        camera.LookAtFromPosition(target + new Vector3(0, 30, 21f), target, Vector3.Up);
    }

    private void BuildWorkerLineup()
    {
        // Allies facing the camera, then enemies turned to show the back: idle, swing, carry wood, carry oil.
        uint id = 1;
        for (int row = 0; row < 2; row++)
            for (int i = 0; i < 4; i++)
            {
                var unit = AddWorker(new Vector2((i - 1.5f) * 2.1f + (row == 0 ? -.3f : .3f), row == 0 ? 1f : -1.2f), row == 0 ? 1u : 2u,
                    i == 1 ? UnitActivity.Gather : UnitActivity.Idle, i >= 2 ? 5 : 0, row == 0 ? 200 : 30, id++);
                if (i == 3) unit.ApplyServerState(new UnitState(UnitActivity.Idle, 5, 0, 0, ResourceType.Oil));
            }
        var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 6.2f, Current = true };
        AddChild(camera);
        camera.LookAtFromPosition(new Vector3(0, 8, 9.5f), new Vector3(0, .85f, 0), Vector3.Up);
    }

    private void AddTree(int species, Vector2 at, uint id)
    {
        var tree = GD.Load<PackedScene>($"res://resources/trees/{TreeScenes[species]}.tscn").Instantiate<ResourceNode>();
        uint hash = id * 2654435761u;
        tree.GetNode<Node3D>("Visual").Rotation = new Vector3(0, (hash >> 8) / 16777216f * Mathf.Tau, 0);
        AddChild(tree);
        tree.Position = new Vector3(at.X, 0, at.Y);
    }

    private Unit AddWorker(Vector2 at, uint team, UnitActivity activity, int carrying, float facing, uint id)
    {
        var unit = GD.Load<PackedScene>("res://units/Worker.tscn").Instantiate<Unit>();
        unit.Initialize(id, 0, team);
        unit.SetLocalTeam(1);
        AddChild(unit);
        unit.ApplyServerPosition(at.X, at.Y);
        unit.ApplyServerState(new UnitState(activity, carrying, 0, 0));
        unit.GetNode<Node3D>("Visual").RotationDegrees = new Vector3(0, facing, 0);
        return unit;
    }
}
