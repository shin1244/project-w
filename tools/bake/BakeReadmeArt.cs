using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

// README 건물 그림용 모델 컷을 투명 배경 PNG로 굽는 개발 도구입니다. 게임 씬에서는 참조하지 않습니다.
// godot --path . res://tools/bake/BakeReadmeArt.tscn -- --out=<폴더>
// 배경·제목은 tools/bake/compose-readme-art.py가 입힙니다.
public partial class BakeReadmeArt : Node
{
    private readonly List<TeamMaterials> _materials = new();

    private record struct Model(string Scene, float X, float Z, float Yaw, uint Team = 1);

    public override async void _Ready()
    {
        string output = "/tmp/readme-art";
        foreach (string arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--out=", StringComparison.Ordinal)) output = arg["--out=".Length..];
        DirAccess.MakeDirRecursiveAbsolute(output);
        try
        {
            foreach ((string name, string scene, float size, float height) in new[] {
                ("building-hq", "TownHall", 13.6f, 3.8f), ("building-hangar", "Barracks", 8.6f, 1.6f),
                ("building-workshop", "Workshop", 9.6f, 1.8f) })
                await Shot($"{output}/{name}.png", new Vector2I(900, 860), size, new Vector3(0, height, 0),
                    new Model($"buildings/{scene}.tscn", 0, 0, 180)); // 앞면(-Z)이 카메라를 보게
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
        foreach (Model model in models) viewport.AddChild(StaticBuilding(model));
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
