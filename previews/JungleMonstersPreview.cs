using Godot;
using System;

// F6: the two jungle monsters, front three-quarter and back, on the jungle's works-yard earth.
// --capture saves docs/images/jungle-monsters.png.
public partial class JungleMonstersPreview : Node3D
{
    public override async void _Ready()
    {
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("141e27"),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color("b8ccd8"), AmbientLightEnergy = .45f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic, GlowEnabled = true
            }
        });
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-48, -30, 0), LightEnergy = 1.1f, LightColor = new Color("fff0d8"),
            ShadowEnabled = true, DirectionalShadowMaxDistance = 40
        });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-25, 145, 0), LightEnergy = .5f, LightColor = new Color("9fc8e9") });
        AddChild(new MeshInstance3D
        {
            Position = new Vector3(0, -.05f, 0),
            Mesh = new PlaneMesh { Size = new Vector2(200, 200), Material = new StandardMaterial3D { AlbedoColor = new Color("4a4036"), Roughness = .95f } }
        });

        string[] scenes = { "JungleBoar", "JungleTreant" };
        float[] x = { -2.6f, 2.4f };
        uint id = 1;
        for (int column = 0; column < scenes.Length; column++)
            for (int row = 0; row < 2; row++)
            {
                var unit = GD.Load<PackedScene>($"res://units/{scenes[column]}.tscn").Instantiate<Unit>();
                unit.Initialize(id++, 0, 0);
                unit.SetLocalTeam(1);
                AddChild(unit);
                unit.ApplyServerPosition(x[column] + (row == 0 ? -1.1f : 1.1f), row == 0 ? .6f : -.8f);
                unit.GetNode<Node3D>("Visual").RotationDegrees = new Vector3(0, row == 0 ? 180 + 30 : 30, 0);
            }

        var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 7.5f, Current = true };
        AddChild(camera);
        camera.LookAtFromPosition(new Vector3(0, 8, 10), new Vector3(0, 1.3f, 0), Vector3.Up);
        GetViewport().Msaa3D = Viewport.Msaa.Msaa4X;

        if (!Array.Exists(OS.GetCmdlineUserArgs(), a => a == "--capture")) return;
        for (int i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = GetViewport().GetTexture().GetImage();
        Error result = image.SavePng("res://docs/images/jungle-monsters.png");
        GD.Print($"Jungle monsters captured: {result}");
        GetTree().Quit(result == Error.Ok ? 0 : 1);
    }
}
