using Godot;

// 실제 ASH 장면을 가짜 서버 메시지로 되풀이해 본다(서버 없음). 이동 모드 수리 → 펴기 → 다친 램머가 한 바퀴 돌며
// 가까워졌다 멀어지는 동안 크레인 수리 → 접기. T 진영색, 1/2 시점(경기 쿼터뷰/옆모습).
public partial class AshPreview : Node3D
{
    // 미리보기용 박자. 실제 값은 서버가 보낸다.
    private const float Cycle = 16, DeployAt = 4, PackAt = 13, Near = 2.6f, Far = 5.5f;
    private const uint TicksPerSecond = 30;

    private Unit _ash, _patient;
    private Camera3D _camera;
    private float _clock;
    private bool _enemy;

    public override void _Ready()
    {
        AddChild(new WorldEnvironment { Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("36464a"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("bacbd4"), AmbientLightEnergy = .55f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic
        }});
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-48, -32, 0), LightEnergy = 1.25f,
            LightColor = new Color("ffe6c1"), ShadowEnabled = true, DirectionalShadowMaxDistance = 40 });
        AddChild(new MeshInstance3D { Position = new Vector3(0, -.02f, 0), Mesh = new PlaneMesh
            { Size = new Vector2(200, 200), Material = new StandardMaterial3D { AlbedoColor = new Color("8b8372"), Roughness = .9f } }});
        _ash = Spawn("Medic", 1);
        _patient = Spawn("Knight", 2);
        _ash.ResolveFocus = _ => _patient;
        _ash.ApplyServerPosition(0, 0);
        _camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 15, Current = true };
        AddChild(_camera);
        SetView(true);
        GetViewport().Msaa3D = Viewport.Msaa.Msaa4X;
    }

    private Unit Spawn(string scene, uint id)
    {
        var unit = GD.Load<PackedScene>($"res://units/{scene}.tscn").Instantiate<Unit>();
        unit.Initialize(id, 7, 1);
        unit.SetLocalTeam(1);
        AddChild(unit);
        unit.ApplyServerState(new UnitState(UnitActivity.Idle, 0, 0, 0));
        return unit;
    }

    public override void _Process(double delta)
    {
        _clock += (float)delta;
        const float site = DeployAt + SteamWalker.TransitionSeconds;
        float t = _clock % Cycle, around = Mathf.Clamp((t - site) / (PackAt - site), 0, 1);
        Vector3 at = Vector3.Right.Rotated(Vector3.Up, around * Mathf.Tau) * Mathf.Lerp(Near, Far, Mathf.Sin(around * Mathf.Pi));
        _patient.ApplyServerPosition(at.X, at.Z);

        uint tick = (uint)(_clock * TicksPerSecond), length = (uint)(SteamWalker.TransitionSeconds * TicksPerSecond);
        _ash.EffectTick = tick;
        bool deployed = t >= DeployAt && t < PackAt;
        SiegeSnapshot siege = _ash.Siege ?? new SiegeSnapshot(_ash.UnitId, SiegeMode.Mobile, 0, 0);
        if (siege.Transitioning && tick >= siege.EndTick)
            _ash.ApplySiege(new SiegeSnapshot(_ash.UnitId, siege.Mode == SiegeMode.Deploying ? SiegeMode.Deployed : SiegeMode.Mobile, 0, 0));
        else if (!siege.Transitioning && deployed != (siege.Mode == SiegeMode.Deployed))
            _ash.ApplySiege(new SiegeSnapshot(_ash.UnitId, deployed ? SiegeMode.Deploying : SiegeMode.Packing, tick, tick + length));
        // 전환하는 동안에는 고치지 않는다.
        uint patient = _ash.Siege is { Transitioning: true } ? 0 : _patient.UnitId;
        if (patient != _ash.HealingTargetId) _ash.ApplyHealing(patient);
    }

    private void SetView(bool match)
    {
        _camera.Position = match ? new Vector3(0, 20, 14) : new Vector3(0, 3, 24);
        _camera.LookAt(new Vector3(0, 1, 0));
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode is Key.Key1 or Key.Key2) SetView(key.Keycode == Key.Key1);
        if (key.Keycode != Key.T) return;
        _enemy = !_enemy;
        _ash.SetLocalTeam(_enemy ? 2u : 1u);
        _patient.SetLocalTeam(_enemy ? 2u : 1u);
    }
}
