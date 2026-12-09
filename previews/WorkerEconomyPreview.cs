using Godot;
using System;

// F6: art for the worker economy. Ground workers trimmed (finished, half done, planned), a gathering
// zone with a drag preview and a clearing zone beside it, stumps in the felled clearing, a storage zone
// with wood and oil piles plus one spilled pile, and workers at work.
// Lit and graded like game/Main.tscn and seen from the game camera's angle.
// --capture saves docs/images/worker-economy.png; add --workers for the worker close-up
// (docs/images/worker-model.png) or --stages for stumps beside grown trees (docs/images/tree-regrowth.png).
public partial class WorkerEconomyPreview : Node3D
{
    private static readonly string[] TreeScenes = { "Oak", "Pine", "Birch", "Linden" };

    public override async void _Ready()
    {
        string[] args = OS.GetCmdlineUserArgs();
        bool capture = Array.Exists(args, a => a == "--capture");
        bool workers = Array.Exists(args, a => a == "--workers");
        bool stages = Array.Exists(args, a => a == "--stages");
        AddLighting();
        AddGrass();
        if (workers) BuildWorkerLineup();
        else if (stages) BuildStages();
        else BuildYard();
        GetViewport().Msaa3D = Viewport.Msaa.Msaa4X;

        if (!capture) return;
        for (int i = 0; i < 12; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = GetViewport().GetTexture().GetImage();
        string path = workers ? "res://docs/images/worker-model.png"
            : stages ? "res://docs/images/tree-regrowth.png" : "res://docs/images/worker-economy.png";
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
        var roads = new BuiltRoads { Name = "BuiltRoads" };
        AddChild(roads);
        roads.Configure(origin, 1f, grid);
        var zones = new LoggingZones { Name = "LoggingZones" };
        AddChild(zones);
        zones.Configure(origin, 1f, grid);

        // A finished road from the left edge that turns toward the camera, then a half-built stretch
        // and a planned one continuing right.
        for (int x = 0; x < 13; x++)
            for (int z = 11; z < 13; z++)
                roads.SetRoad(new Vector2I(x, z), BuiltRoads.RoadState.Done);
        for (int z = 13; z < 18; z++)
            for (int x = 7; x < 9; x++)
                roads.SetRoad(new Vector2I(x, z), BuiltRoads.RoadState.Done);
        for (int x = 13; x < 19; x++)
            for (int z = 11; z < 13; z++)
                roads.SetRoad(new Vector2I(x, z), BuiltRoads.RoadState.Building, (x - 12) / 7f);
        for (int x = 19; x < 26; x++)
            for (int z = 11; z < 13; z++)
                roads.SetRoad(new Vector2I(x, z), BuiltRoads.RoadState.Planned);

        // The logging zone over the back half, with a drag adding cells and one removing them.
        for (int x = 2; x < 17; x++)
            for (int z = 1; z < 9; z++)
                zones.SetZone(new Vector2I(x, z), true);
        zones.SetPreview(new Rect2I(17, 1, 6, 5), false);
        // A clearing zone beside it on the right, in its own colour (MapWorld's ClearingZoneColor).
        var clearing = new LoggingZones { Name = "ClearingZones", Lift = 0.014f };
        AddChild(clearing);
        clearing.Configure(origin, 1f, grid);
        clearing.SetZoneColor(new Color(0.78f, 0.42f, 0.28f));
        for (int x = 23; x < 28; x++)
            for (int z = 1; z < 9; z++)
                clearing.SetZone(new Vector2I(x, z), true);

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
        // The cleared plot: stumps left by the felling, open ground until the trees regrow.
        var stumpRng = new RandomNumberGenerator { Seed = 7 };
        for (int i = 0; i < 14; i++)
        {
            var holder = new Node3D { Rotation = new Vector3(0, stumpRng.Randf() * Mathf.Tau, 0) };
            AddChild(holder);
            holder.Position = new Vector3(origin.X + stumpRng.RandfRange(3f, 12.5f), 0, origin.Y + stumpRng.RandfRange(3f, 8.5f));
            var stump = GD.Load<PackedScene>("res://resources/trees/FelledTree.tscn").Instantiate<Node3D>();
            holder.AddChild(stump);
            stump.Set("species", i % 4);
        }

        // Workers: two felling at the zone's edge, one carrying logs down the road, one laying setts.
        AddWorker(origin + new Vector2(14.5f, 5.2f), 1, UnitActivity.Gather, 0, 200, id++);
        AddWorker(origin + new Vector2(16.2f, 3.6f), 1, UnitActivity.Gather, 0, 140, id++);
        AddWorker(origin + new Vector2(5.5f, 12f), 1, UnitActivity.Idle, 5, 270, id++);
        AddWorker(origin + new Vector2(16.5f, 12.4f), 2, UnitActivity.Build, 0, 90, id++);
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

    // Each species as a stump and grown back: like Dota 2 there is nothing in between.
    private void BuildStages()
    {
        string[] labels = { "벌목됨 (지을 수 있음)", "다시 자람 (막힘)" };
        const float spacing = 3.6f;
        for (int species = 0; species < 4; species++)
        {
            float z = (species - 1.5f) * 2.3f;
            var holder = new Node3D { Position = new Vector3(-spacing * .5f, 0, z), Rotation = new Vector3(0, species * 1.3f, 0) };
            AddChild(holder);
            var felled = GD.Load<PackedScene>("res://resources/trees/FelledTree.tscn").Instantiate<Node3D>();
            holder.AddChild(felled);
            felled.Set("species", species);
            AddTree(species, new Vector2(spacing * .5f, z), (uint)(species + 7));
        }
        var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 10.5f, Current = true };
        AddChild(camera);
        camera.LookAtFromPosition(new Vector3(0, 11, 13), new Vector3(0, 1.2f, -1f), Vector3.Up);
        var canvas = new CanvasLayer();
        AddChild(canvas);
        for (int column = 0; column < labels.Length; column++)
        {
            var label = new Label
            {
                Text = labels[column], HorizontalAlignment = HorizontalAlignment.Center,
                Position = new Vector2(camera.UnprojectPosition(new Vector3((column - .5f) * spacing, 0, 0)).X - 160, 18),
                Size = new Vector2(320, 40)
            };
            label.AddThemeFontSizeOverride("font_size", 24);
            label.AddThemeColorOverride("font_color", new Color("f0e8d5"));
            label.AddThemeColorOverride("font_outline_color", new Color("1a1714"));
            label.AddThemeConstantOverride("outline_size", 6);
            canvas.AddChild(label);
        }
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
