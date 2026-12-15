using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

// README 그림용 모델 컷을 투명 배경 PNG로 굽는 개발 도구입니다. 게임 씬에서는 참조하지 않습니다.
// godot --path . res://tools/BakeReadmeArt.tscn -- --out=<폴더>
// 배경·제목은 tools/compose-readme-art.py가 입힙니다.
public partial class BakeReadmeArt : Node
{
    private readonly List<TeamMaterials> _materials = new();

    private record struct Model(string Scene, float X, float Z, float Yaw, uint Team = 1, bool Deployed = false, float Scale = 1);

    public override async void _Ready()
    {
        string output = "/tmp/readme-art";
        foreach (string arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--out=", StringComparison.Ordinal)) output = arg["--out=".Length..];
        DirAccess.MakeDirRecursiveAbsolute(output);
        try
        {
            // 대표 그림: 지휘관이 뽑는 기체(헤비) 다섯.
            await Shot($"{output}/heavies.png", new Vector2I(2000, 900), 9.4f, new Vector3(0, 1.1f, 0),
                new Model("units/SteamArtillery.tscn", .6f, -.8f, 205, Deployed: true),
                new Model("units/Knight.tscn", -3.5f, -3f, 165),
                new Model("units/FlameAutomaton.tscn", -6.9f, -4.1f, 170),
                new Model("units/Archer.tscn", 4.1f, 2.2f, 160),
                new Model("units/Medic.tscn", 6.6f, 4.9f, 150));
            foreach ((string name, string scene, float size, float height) in new[] {
                ("hero-wolf", "HeroTest", 5.4f, 1.1f), ("hero-golem", "HeroGolem", 4.8f, 1.5f),
                ("hero-marshal", "HeroMarshal", 4.3f, 1.35f), ("hero-hunter", "HeroRanger", 4.1f, 1.2f) })
                await Shot($"{output}/{name}.png", new Vector2I(700, 860), size, new Vector3(0, height, 0),
                    new Model($"units/{scene}.tscn", 0, 0, 175));
            foreach ((string name, string scene, float size, float height) in new[] {
                ("building-hq", "TownHall", 9.8f, 2.8f), ("building-hangar", "Barracks", 7.2f, 1.3f),
                ("building-workshop", "Workshop", 7.6f, 1.6f) })
                await Shot($"{output}/{name}.png", new Vector2I(900, 860), size, new Vector3(0, height, 0),
                    new Model($"buildings/{scene}.tscn", 0, 0, 0));
            GD.Print($"README art: {output}");
        }
        catch (Exception error)
        {
            GD.PrintErr(error);
            GetTree().Quit(1);
            return;
        }
        GetTree().Quit();
    }

    private async Task Shot(string path, Vector2I size, float cameraSize, Vector3 look, params Model[] models)
    {
        var viewport = new SubViewport
        {
            Size = size, OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa8X,
            GuiDisableInput = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always
        };
        AddChild(viewport);
        viewport.AddChild(new WorldEnvironment { Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.ClearColor,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("d9cdb4"), AmbientLightEnergy = .62f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic
        }});
        // 금빛 하늘 아래 경기와 같은 방향: 따뜻한 해, 반대편의 차가운 역광.
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-46, -38, 0), LightEnergy = 1.45f,
            LightColor = new Color("ffe2b0"), ShadowEnabled = true, DirectionalShadowMaxDistance = 40 });
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-22, 150, 0), LightEnergy = .75f,
            LightColor = new Color("a9c6e8") });
        foreach (Model model in models)
        {
            Node3D node = model.Scene.StartsWith("buildings/", StringComparison.Ordinal)
                ? StaticBuilding(model) : LiveUnit(model, viewport);
            if (node.GetParent() == null) viewport.AddChild(node);
        }
        var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = cameraSize, Current = true };
        viewport.AddChild(camera);
        // 경기 카메라처럼 위에서 비스듬히, 조금 더 눕혀 옆모습이 보이게.
        camera.Position = look + new Vector3(-9, 9.5f, 13);
        camera.LookAt(look);
        for (int i = 0; i < 40; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = viewport.GetTexture().GetImage();
        Error result = image.SavePng(path);
        if (result != Error.Ok) throw new InvalidOperationException($"{path}: {result}");
        viewport.QueueFree();
    }

    private static Node3D LiveUnit(Model model, SubViewport viewport)
    {
        var unit = GD.Load<PackedScene>($"res://{model.Scene}").Instantiate<Unit>();
        unit.Initialize(1, 7, model.Team);
        unit.SetLocalTeam(1);
        viewport.AddChild(unit);
        unit.ApplyServerPosition(model.X, model.Z);
        unit.GetNode<Node3D>("Visual").RotationDegrees = new Vector3(0, model.Yaw, 0);
        unit.ApplyServerState(new UnitState(UnitActivity.Idle, 0, 0, 0));
        if (unit.UnitType == UnitCatalog.SteamArtillery)
            unit.ApplySiege(new SiegeSnapshot(unit.UnitId, model.Deployed ? SiegeMode.Deployed : SiegeMode.Mobile, 0, 0));
        unit.HealthBar.Visible = false;
        unit.GetNodeOrNull<Node3D>("SelectionRing")?.Hide();
        return unit;
    }

    private Node3D StaticBuilding(Model model)
    {
        var root = new Node3D { Position = new Vector3(model.X, 0, model.Z), RotationDegrees = new Vector3(0, model.Yaw, 0) };
        Node source = GD.Load<PackedScene>($"res://{model.Scene}").Instantiate();
        foreach (string childName in new[] { "Visual", "Turret" })
        {
            Node3D visual = source.GetNodeOrNull<Node3D>(childName);
            if (visual == null) continue;
            ClearOwners(visual);
            source.RemoveChild(visual);
            root.AddChild(visual);
        }
        source.Free();
        var materials = new TeamMaterials(root);
        materials.Apply(model.Team, 1);
        _materials.Add(materials);
        return root;
    }

    private static void ClearOwners(Node node)
    {
        node.Owner = null;
        foreach (Node child in node.GetChildren()) ClearOwners(child);
    }

    public override void _ExitTree()
    {
        foreach (TeamMaterials materials in _materials) materials.Dispose();
        _materials.Clear();
    }
}
