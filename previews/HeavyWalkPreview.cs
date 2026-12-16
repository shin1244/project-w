using Godot;
using System;
using System.Collections.Generic;

// 헤비(램머·타카·ASH)가 서버 이동 속도로 걷는 모습을 경기 카메라 각도로 봅니다.
// F6으로 열거나 --write-movie로 프레임을 뽑습니다(docs/art-direction.md#걸음과-무게).
// -- --size=22 줌(직교 크기), --side 옆모습, --only=Archer 한 기체만, --quit 5초 뒤 종료.
public partial class HeavyWalkPreview : Node3D
{
    // Presentation fixture near the barracks walkers' speed, never used by gameplay. The server
    // owns real speeds; -- --speed=N tries another.
    private float _speed = 4.86f;
    private static readonly string[] Rows = { "Knight", "Archer", "Medic" };
    private readonly List<(Unit Unit, float Z)> _units = new();
    private Camera3D _camera;
    private float _time;
    private bool _side; // 옆에서 본 다리 점검용

    public override void _Ready()
    {
        AddChild(new WorldEnvironment { Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("2a3238"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("c4d0d6"), AmbientLightEnergy = .6f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic
        }});
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, -30, 0), LightEnergy = 1.2f,
            LightColor = new Color("fff0d8"), ShadowEnabled = true, DirectionalShadowMaxDistance = 60 });
        var checker = Image.CreateEmpty(2, 2, false, Image.Format.Rgb8);
        checker.SetPixel(0, 0, new Color("5d6a6c")); checker.SetPixel(1, 1, new Color("5d6a6c"));
        checker.SetPixel(1, 0, new Color("535f61")); checker.SetPixel(0, 1, new Color("535f61"));
        AddChild(new MeshInstance3D { Position = new Vector3(0, -.02f, 0), Mesh = new PlaneMesh
        {
            Size = new Vector2(400, 60),
            Material = new StandardMaterial3D { AlbedoTexture = ImageTexture.CreateFromImage(checker),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest, Uv1Scale = new Vector3(200, 30, 1), Roughness = .9f }
        }});
        string only = Array.Find(OS.GetCmdlineUserArgs(), a => a.StartsWith("--only="))?[7..];
        for (int i = 0; i < Rows.Length; i++)
        {
            if (only != null && Rows[i] != only) continue;
            var unit = GD.Load<PackedScene>($"res://units/{Rows[i]}.tscn").Instantiate<Unit>();
            unit.Initialize((uint)i + 1, 7, 1); unit.SetLocalTeam(1); AddChild(unit);
            float z = (i - 1) * 5.5f;
            unit.ApplyServerPosition(-1.5f, z);
            unit.GetNode<Node3D>("Visual").Rotation = new Vector3(0, -Mathf.Pi / 2, 0);
            _units.Add((unit, z));
        }
        float size = 22;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--size=")) size = float.Parse(arg[7..], System.Globalization.CultureInfo.InvariantCulture);
            if (arg.StartsWith("--speed=")) _speed = float.Parse(arg[8..], System.Globalization.CultureInfo.InvariantCulture);
        }
        // Main.tscn 경기 카메라와 같은 기울기(아래로 약 55.6도).
        _side = Array.Exists(OS.GetCmdlineUserArgs(), a => a == "--side");
        _camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = size, Current = true,
            Basis = new Basis(Vector3.Right, _side ? -.12f : -Mathf.Asin(.8247289f)), Far = 400 };
        AddChild(_camera);
        GetViewport().Msaa3D = Viewport.Msaa.Msaa2X;
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        // 1초 서 있다가 걷기 시작해 3초 걷고, 다시 1초 멈춘다.
        float walking = Mathf.Clamp(_time - 1, 0, 3);
        foreach ((Unit unit, float z) in _units)
            unit.ApplyServerPosition(-1.5f + walking * _speed, z);
        float center = -1.5f + walking * _speed;
        _camera.Position = new Vector3(center, 0, 0) + (_side ? new Vector3(0, 1.4f + 60 * .12f, 60) : new Vector3(0, 105, 72) * .5f);
        if (_time > 5.2f && OS.GetCmdlineUserArgs().Length > 0 && Array.Exists(OS.GetCmdlineUserArgs(), a => a == "--quit")) GetTree().Quit();
    }
}
