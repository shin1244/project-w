using Godot;

// 실제 타카 장면을 가짜 서버 메시지로 되풀이해 본다(서버 없음). 이동 모드 사격 → 펴기 → 표적이 한 바퀴 돌며
// 가까워졌다 멀어지는 동안 현장 모드 사격 → 접기. T 진영색, 1/2 시점(경기 쿼터뷰/옆모습).
public partial class TakaPreview : Node3D
{
    // 미리보기용 박자. 실제 값은 서버가 보낸다.
    private const float Cycle = 14, DeployAt = 4, PackAt = 11, Interval = 1.4f, Range = 8, Transition = 2;
    private const uint TicksPerSecond = 30;

    private Unit _taka, _target;
    private Camera3D _camera;
    private float _clock;
    private uint _swings;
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
        _taka = Spawn("Archer", 1, 7, 1);
        _target = Spawn("Knight", 2, 9, 2);
        _taka.ResolveFocus = _ => _target;
        _taka.Stats = new StatsSnapshot(_taka.UnitId, 1, Range, Interval, 4, 10);
        _taka.ApplyServerPosition(0, 0);
        _taka.ApplyServerState(new UnitState(UnitActivity.Attack, 0, _target.UnitId, 0));
        _camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 17, Current = true };
        AddChild(_camera);
        SetView(true);
        GetViewport().Msaa3D = Viewport.Msaa.Msaa4X;
    }

    private Unit Spawn(string scene, uint id, uint owner, uint team)
    {
        var unit = GD.Load<PackedScene>($"res://units/{scene}.tscn").Instantiate<Unit>();
        unit.Initialize(id, owner, team);
        unit.SetLocalTeam(1);
        AddChild(unit);
        return unit;
    }

    public override void _Process(double delta)
    {
        _clock += (float)delta;
        float t = _clock % Cycle, around = Mathf.Clamp((t - DeployAt - Transition) / (PackAt - DeployAt - Transition), 0, 1);
        float distance = Mathf.Lerp(Range, 3.5f, Mathf.Sin(around * Mathf.Pi));
        Vector3 at = Vector3.Right.Rotated(Vector3.Up, around * Mathf.Tau) * distance;
        _target.ApplyServerPosition(at.X, at.Z);

        uint tick = (uint)(_clock * TicksPerSecond), length = (uint)(Transition * TicksPerSecond);
        _taka.EffectTick = tick;
        bool deployed = t >= DeployAt && t < PackAt;
        SiegeSnapshot siege = _taka.Siege ?? new SiegeSnapshot(_taka.UnitId, SiegeMode.Mobile, 0, 0);
        if (siege.Transitioning && tick >= siege.EndTick)
            _taka.ApplySiege(new SiegeSnapshot(_taka.UnitId, siege.Mode == SiegeMode.Deploying ? SiegeMode.Deployed : SiegeMode.Mobile, 0, 0));
        else if (!siege.Transitioning && deployed != (siege.Mode == SiegeMode.Deployed))
            _taka.ApplySiege(new SiegeSnapshot(_taka.UnitId, deployed ? SiegeMode.Deploying : SiegeMode.Packing, tick, tick + length));

        uint swings = (uint)(_clock / Interval);
        if (swings == _swings) return;
        _swings = swings;
        _taka.ApplyServerState(_taka.State with { SwingSequence = swings });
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
        _taka.SetLocalTeam(_enemy ? 2u : 1u);
    }
}
