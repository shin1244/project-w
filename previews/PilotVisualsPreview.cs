using Godot;
using System;
using System.Collections.Generic;

// F6: presentation-only samples using the live pilot scenes; no server or game rules.
public partial class PilotVisualsPreview : Control
{
    private readonly List<Unit> _pilots = new();
    private Control _layout;
    private bool _walk, _enemy;
    private double _clock;
    private uint _swing;

    public override async void _Ready()
    {
        AddChild(new ColorRect { Color = new Color("101b28"), Size = new Vector2(1440, 900), MouseFilter = MouseFilterEnum.Ignore });
        _layout = new Control();
        AddChild(_layout);
        Label("BURN QUARTER / PILOT PRESENTATION", new Vector2(28, 22), 26);
        Label("Space walk   A attack   Q/W/E/R skills   T team colors", new Vector2(28, 840), 21);
        string[] scenes = { "HeroTest", "HeroGolem", "HeroMarshal", "HeroRanger" };
        string[] names = { "MUTANT WOLF", "STEAM GOLEM", "MARSHAL", "BOUNTY HUNTER" };
        for (int i = 0; i < scenes.Length; i++)
        {
            Label(names[i], new Vector2(28 + i * PanelStep, 76), 22);
            AddView(scenes[i], i);
        }
        var args = OS.GetCmdlineUserArgs();
        bool capture = Array.IndexOf(args, "--capture") >= 0;
        if (!capture) return;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        // Deterministic samples show the selected effects without changing game state.
        _pilots[0].WolfEffects = new WolfEffectSnapshot(1, true, 90);
        _pilots[1].GolemEffects = new GolemEffectSnapshot(2, true);
        _pilots[1].HealthBar.ApplyShield(25);
        Play(_pilots[0], 2);
        Play(_pilots[1], 1);
        Play(_pilots[2], 0);
        Play(_pilots[3], 3);
        foreach (Unit pilot in _pilots)
            foreach (Node child in pilot.GetChildren())
                if (child is ISkillPresentation)
                {
                    child.SetProcess(false);
                    child._Process(.09);
                }
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = GetViewport().GetTexture().GetImage();
        Error result = image.SavePng("res://docs/images/hero-visuals.png");
        GD.Print($"Hero presentation capture: {result}");
        GetTree().Quit(result == Error.Ok ? 0 : 1);
    }

    private const int PanelStep = 350, PanelWidth = 338;

    private void AddView(string scene, int index)
    {
        var panel = new SubViewportContainer { Position = new Vector2(24 + index * PanelStep, 120), Size = new Vector2(PanelWidth, 680), Stretch = true };
        _layout.AddChild(panel);
        var view = new SubViewport { Size = new Vector2I(PanelWidth, 680), OwnWorld3D = true,
            Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        panel.AddChild(view);
        view.AddChild(new WorldEnvironment { Environment = new Godot.Environment {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("1b2b39"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("cadce7"), AmbientLightEnergy = .7f } });
        view.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-48, -35, 0),
            LightColor = new Color("fff0d5"), LightEnergy = 1.2f });
        view.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-25, 130, 0),
            LightColor = new Color("9acdea"), LightEnergy = .55f });
        view.AddChild(new MeshInstance3D { Position = Vector3.Down * .035f,
            Mesh = new PlaneMesh { Size = new Vector2(200, 200), Material = new StandardMaterial3D {
                AlbedoColor = new Color("21333e"), Roughness = .9f } } });
        Unit pilot = GD.Load<PackedScene>($"res://units/{scene}.tscn").Instantiate<Unit>();
        pilot.Initialize((uint)index + 1, 7, 1);
        pilot.SetLocalTeam(1);
        view.AddChild(pilot);
        pilot.ApplyServerPosition(0, 0);
        pilot.ApplyServerState(new UnitState(UnitActivity.Idle, 0, 0, 0));
        pilot.HealthBar.Apply(100, 100);
        var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal,
            Size = index switch { 0 => 6.6f, 1 => 6.6f, 3 => 6.0f, _ => 5.4f }, Position = new Vector3(5, 4.2f, -7), Current = true };
        view.AddChild(camera);
        camera.LookAt(new Vector3(0, index is 2 or 3 ? 1.65f : 1.2f, 0));
        _pilots.Add(pilot);
    }

    public override void _Process(double delta)
    {
        if (_layout == null) return;
        _layout.Scale = GetViewportRect().Size / new Vector2(1440, 900);
        _clock += delta;
        foreach (Unit pilot in _pilots)
        {
            pilot.EffectTick = (uint)(_clock * 30);
            if (_walk) pilot.ApplyServerPosition(0, Mathf.Sin((float)_clock * 2) * .6f);
        }
    }

    private static void Play(Unit pilot, int slot)
    {
        foreach (Node child in pilot.GetChildren())
            if (child is ISkillPresentation presentation) presentation.PlaySkill(slot);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode == Key.Space) _walk = !_walk;
        if (key.Keycode == Key.T)
        {
            _enemy = !_enemy;
            foreach (Unit pilot in _pilots) pilot.Initialize(pilot.UnitId, 7, _enemy ? 2u : 1u);
        }
        if (key.Keycode == Key.A)
        {
            _swing++;
            foreach (Unit pilot in _pilots) pilot.ApplyServerState(new UnitState(UnitActivity.Attack, 0, 0, _swing));
        }
        int slot = key.Keycode switch { Key.Q => 0, Key.W => 1, Key.E => 2, Key.R => 3, _ => -1 };
        if (slot < 0) return;
        foreach (Unit pilot in _pilots)
        {
            uint until = pilot.EffectTick + 90;
            pilot.WolfEffects = new WolfEffectSnapshot(pilot.UnitId, slot == 1, slot == 2 ? until : 0);
            pilot.GolemEffects = new GolemEffectSnapshot(pilot.UnitId, slot == 3);
            pilot.MarshalEffects = new MarshalEffectSnapshot(pilot.UnitId, slot == 2 ? until : 0, slot == 3 ? until : 0);
            pilot.HealthBar.ApplyShield(slot == 1 ? 25 : 0);
            Play(pilot, slot);
        }
    }

    private void Label(string text, Vector2 position, int size)
    {
        var label = new Godot.Label { Text = text, Position = position };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", new Color("e6dfcf"));
        _layout.AddChild(label);
    }
}
