using Godot;
using System.Collections.Generic;

// 타설포의 경기 연출. 서버 상태만 따라가며 규칙은 바꾸지 않는다. 자세는 PourCannonRig, 매연과 먼지는 PourCannonEffects,
// 날아가는 포탄은 WorkshopShellFlight가 맡고, 포구 화염은 여기서 그린다.
//  - 걷기: 화면에서 움직인 거리. 하체는 걷는 쪽을 보고, 상체는 표적을 본다.
//  - 모드 전환: SIEGE_STATE 진행률. 공격만으로는 펴지 않는다.
//  - 공격: STATE 공격 번호가 바뀔 때 쏜다.
public partial class WorkshopMachineVisual : Node3D
{
    private Unit _unit;
    private Node3D _visual, _model;
    private PourCannonRig _rig;
    private readonly SiteModeClock _mode = new();
    private Vector3 _previousPosition;
    private readonly List<MeshInstance3D> _fire = new();
    private readonly List<MeshInstance3D> _sparks = new();
    private readonly List<MeshInstance3D> _smoke = new();
    private MeshInstance3D _flashCore, _flashRing;
    private StandardMaterial3D _flashMat, _ringMat, _sparkMat, _smokeMat;
    private Node3D _fireRoot, _shotTarget;
    private float _clock, _shotAge = 10;
    // 하체가 향한 방향(세계 기준). 서서 쏠 때는 유닛이 표적 쪽으로 돌아도 하체는 그대로 두고 상체만 돈다.
    private float _heading;
    private bool _ready, _siegeShot, _shown;

    private static readonly SphereMesh PuffMesh = new() { Radius = .5f, Height = 1, RadialSegments = 8, Rings = 4 };
    private static readonly CylinderMesh FlashConeMesh = new() { TopRadius = .01f, BottomRadius = .34f, Height = 1, RadialSegments = 10, Rings = 1 };
    private static readonly TorusMesh FlashRingMesh = new() { InnerRadius = .28f, OuterRadius = .40f, Rings = 14, RingSegments = 6 };
    private static readonly BoxMesh SparkMesh = new() { Size = new Vector3(.042f, .042f, .42f) };

    private static StandardMaterial3D FireMaterial(string color) => new()
    {
        AlbedoColor = new Color(color), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        EmissionEnabled = true, Emission = new Color(color), EmissionEnergyMultiplier = 1.3f
    };
    private static readonly StandardMaterial3D Orange = FireMaterial("f77b28");
    private static readonly StandardMaterial3D Yellow = FireMaterial("ffdf74");

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        _visual = _unit.GetNode<Node3D>("Visual");
        _model = _visual.GetNode<Node3D>("Rig");
        _rig = new PourCannonRig(_model);
        _rig.Fired += OnFired;
        _rig.Stepped += foot => _unit.GetNodeOrNull<MachineWeight>("MachineWeight")?.Stomp(foot);
        _rig.Pose(_mode.Seconds, _mode.Packing, 0);
        _previousPosition = _unit.GlobalPosition;

        _fireRoot = new Node3D { Name = "MuzzleFire", Visible = false, TopLevel = true };
        AddChild(_fireRoot);
        for (int i = 0; i < 3; i++)
        {
            var flame = new MeshInstance3D { Mesh = PuffMesh, MaterialOverride = i % 2 == 0 ? Orange : Yellow,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _fireRoot.AddChild(flame); _fire.Add(flame);
        }
        _flashMat = new StandardMaterial3D
        {
            AlbedoColor = new Color("ffd37a"),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _flashCore = new MeshInstance3D
        {
            Name = "FlashCore",
            Mesh = FlashConeMesh,
            MaterialOverride = _flashMat,
            Rotation = new Vector3(-Mathf.Pi * .5f, 0, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _fireRoot.AddChild(_flashCore);

        _ringMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, .70f, .30f, .90f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _flashRing = new MeshInstance3D
        {
            Name = "FlashRing",
            Mesh = FlashRingMesh,
            MaterialOverride = _ringMat,
            Rotation = new Vector3(Mathf.Pi * .5f, 0, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _fireRoot.AddChild(_flashRing);

        _sparkMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, .64f, .24f, .95f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        for (int i = 0; i < 8; i++)
        {
            var spark = new MeshInstance3D
            {
                Name = $"Spark{i}",
                Mesh = SparkMesh,
                MaterialOverride = _sparkMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _fireRoot.AddChild(spark);
            _sparks.Add(spark);
        }

        _smokeMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(.78f, .79f, .75f, .58f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        for (int i = 0; i < 6; i++)
        {
            var puff = new MeshInstance3D
            {
                Name = $"Smoke{i}",
                Mesh = PuffMesh,
                MaterialOverride = _smokeMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _fireRoot.AddChild(puff);
            _smoke.Add(puff);
        }

        _unit.StateChanged += OnStateChanged;
        ProcessPriority = 10;
        _ready = true;
    }

    public override void _Process(double delta)
    {
        if (_unit.IsDying) { ClearShot(); _rig.Stop(); SetProcess(false); return; }
        float dt = Mathf.Max(0, (float)delta);
        _clock += dt; _shotAge += dt;
        Vector3 step = _unit.GlobalPosition - _previousPosition;
        _previousPosition = _unit.GlobalPosition;
        if (step.Length() >= 1) step = Vector3.Zero;
        bool shown = _unit.IsVisibleInTree(), appeared = shown && !_shown;
        _shown = shown;
        if (_mode.Follow(_unit.Siege, _unit.RenderTick, dt)) { _rig.CancelAttack(); ClearShot(); }
        if (!shown) { ClearShot(); return; }
        // 발 먼지는 발이 땅을 디디는 순간에 낸다.
        if (_unit.GetNodeOrNull<MachineWeight>("MachineWeight") is { } weight) weight.FootfallDriven = true;
        Face(step, dt, appeared);
        Aim();
        if (appeared) _rig.Resume();
        _rig.Walk(step.Length() / Scale3D, dt);
        _rig.Pose(_mode.Seconds, _mode.Packing, dt);
        UpdateFire();
    }

    private float Scale3D => _model.GlobalBasis.X.Length();
    private bool Planted => _unit.Siege is { } siege && siege.Mode != SiegeMode.Mobile;

    private void Face(Vector3 step, float dt, bool appeared)
    {
        float yaw = _visual.GlobalRotation.Y;
        if (appeared) _heading = yaw;
        else if (!Planted && step.LengthSquared() > dt * dt * .04f) _heading = Mathf.RotateToward(_heading, Mathf.Atan2(-step.X, -step.Z), dt * 5);
        _model.Rotation = new Vector3(0, Mathf.AngleDifference(yaw, _heading), 0);
    }

    private void Aim()
    {
        if (!VisibleTarget(_unit.ActionTarget)) { _rig.AimAhead(); return; }
        float reach = (_unit.Stats is { Range: > 0 } stats ? stats.Range : 12) / Scale3D;
        _rig.AimAt(_model.ToLocal(TargetCenter(_unit.ActionTarget)), reach);
    }

    private static bool VisibleTarget(Node3D target) => target != null && GodotObject.IsInstanceValid(target)
        && target.IsInsideTree() && !target.IsQueuedForDeletion() && target.IsVisibleInTree()
        && (target is not Unit unit || !unit.IsDying);

    private void OnStateChanged(UnitState state, bool swung)
    {
        if (_unit.IsDying || !swung || state.Activity != UnitActivity.Attack || !_unit.IsVisibleInTree()) return;
        // 서버는 전환 중에 공격하지 않는다. 늦게 온 메시지로도 쏘지 않는다.
        if (_unit.Siege?.Transitioning == true || !VisibleTarget(_unit.ActionTarget)) return;
        bool site = _unit.Siege?.Mode == SiegeMode.Deployed;
        float interval = _unit.Stats is { Interval: > 0 } stats ? stats.Interval : 1.5f;
        // 마지막 프레임 뒤에 유닛이 돌았을 수 있으니 하체 방향부터 다시 맞추고 겨눈다.
        Face(Vector3.Zero, 0, false);
        Aim();
        _shotTarget = _unit.ActionTarget;
        _rig.Shoot(site, Mathf.Max(1, (site ? PourCannonRig.SiteShotSeconds : PourCannonRig.ShotSeconds) / interval));
    }

    private void OnFired(bool site)
    {
        if (!VisibleTarget(_shotTarget)) return;
        _shotAge = 0;
        _siegeShot = site;
        var shell = new WorkshopShellFlight { Name = "WorkshopShell", Siege = site };
        _unit.AddChild(shell);
        shell.Launch(_rig.Muzzle.GlobalPosition, TargetCenter(_shotTarget), _shotTarget);
        UpdateFire();
    }

    private static Vector3 TargetCenter(Node3D target) => target.GlobalPosition + Vector3.Up *
        (target is Unit unit ? unit.HealthBarHeight * .42f : 1.1f);

    private void UpdateFire()
    {
        float duration = _siegeShot ? .36f : .20f;
        if (_shotAge >= duration || !VisibleTarget(_shotTarget)) { _fireRoot.Visible = false; return; }
        Vector3 end = TargetCenter(_shotTarget), start = _rig.Muzzle.GlobalPosition;
        Vector3 direction = end - start;
        if (direction.LengthSquared() < .01f) { ClearShot(); return; }
        _fireRoot.Visible = true;
        _fireRoot.GlobalPosition = start;
        if (_siegeShot)
            _fireRoot.GlobalBasis = _rig.Muzzle.GlobalBasis.Orthonormalized();
        else
            _fireRoot.LookAt(end, Mathf.Abs(direction.Normalized().Dot(Vector3.Up)) > .99f ? Vector3.Right : Vector3.Up);

        float scaleBoost = _siegeShot ? 2.15f : .95f;

        // 1. Inner flame plume (0..140ms mobile / 0..200ms siege)
        float flameDur = _siegeShot ? .20f : .13f;
        float ft = Mathf.Clamp(_shotAge / flameDur, 0, 1);
        float strength = ft < 1 ? Mathf.Sin(Mathf.Pi * Mathf.Clamp(ft, .05f, .99f)) : 0;
        float length = _siegeShot ? 1.55f : .58f;
        for (int i = 0; i < _fire.Count; i++)
        {
            _fire[i].Visible = ft < 1;
            if (!_fire[i].Visible) continue;
            float fraction = (i + .5f) / _fire.Count;
            float width = (.14f + fraction * .22f) * (.55f + strength * .45f) * (_siegeShot ? 1.75f : 1.05f);
            _fire[i].Position = new Vector3(Mathf.Sin(_clock * 55 + i * 2) * .03f, Mathf.Sin(i * 3 + _clock * 40) * .03f, -length * fraction);
            _fire[i].Scale = new Vector3(width, width, length / _fire.Count * 2.4f);
        }

        // 2. Directional gaslight-to-furnace blast cone
        float ct = Mathf.Clamp(_shotAge / (_siegeShot ? .15f : .09f), 0, 1);
        _flashCore.Visible = ct < 1;
        if (_flashCore.Visible)
        {
            float punch = Mathf.Sin(Mathf.Pow(ct, .45f) * Mathf.Pi);
            float w = (.36f + .44f * punch) * scaleBoost;
            float len = (.68f + .88f * punch) * scaleBoost;
            _flashCore.Position = new Vector3(0, 0, -(.08f + len * .45f));
            _flashCore.Scale = new Vector3(w, len, w);
            _flashMat.AlbedoColor = new Color(1f, Mathf.Lerp(.90f, .48f, ct), Mathf.Lerp(.60f, .18f, ct), (1 - ct) * .96f);
        }

        // 3. Expanding muzzle pressure ring
        float rt = Mathf.Clamp(_shotAge / (_siegeShot ? .24f : .15f), 0, 1);
        _flashRing.Visible = rt < 1;
        if (_flashRing.Visible)
        {
            float ease = 1 - (1 - rt) * (1 - rt);
            float r = (.32f + 1.85f * ease) * scaleBoost;
            _flashRing.Position = new Vector3(0, 0, -(.08f + ease * .85f * scaleBoost));
            _flashRing.Scale = new Vector3(r, .55f * scaleBoost, r);
            _ringMat.AlbedoColor = new Color(1f, Mathf.Lerp(.82f, .44f, rt), Mathf.Lerp(.42f, .16f, rt), (1 - rt) * .90f);
        }

        // 4. Fiery muzzle sparks spraying forward
        float st = Mathf.Clamp(_shotAge / (_siegeShot ? .26f : .16f), 0, 1);
        _sparkMat.AlbedoColor = new Color(1f, Mathf.Lerp(.78f, .40f, st), Mathf.Lerp(.34f, .12f, st), (1 - st) * .95f);
        for (int i = 0; i < _sparks.Count; i++)
        {
            MeshInstance3D spark = _sparks[i];
            spark.Visible = st < 1;
            if (!spark.Visible) continue;
            float angle = i * (Mathf.Tau / _sparks.Count) + .25f;
            float spread = (_siegeShot ? .58f : .38f) * (.72f + (i % 3) * .24f);
            float dist = (.16f + st * (_siegeShot ? 2.45f : 1.35f)) * (.80f + (i % 2) * .28f);
            Vector3 dir = new Vector3(Mathf.Cos(angle) * spread, Mathf.Sin(angle) * spread, -1).Normalized();
            spark.Position = dir * dist;
            spark.LookAt(_fireRoot.ToGlobal(spark.Position + dir), Vector3.Up);
            spark.Scale = new Vector3(1, 1, (1.15f - .65f * st) * (_siegeShot ? 1.55f : .95f));
        }

        // 5. Billowing warm steam & cannon smoke puffs
        float smt = _shotAge / duration;
        _smokeMat.AlbedoColor = new Color(.78f, .78f, .74f, (1 - smt) * (_siegeShot ? .64f : .48f));
        for (int i = 0; i < _smoke.Count; i++)
        {
            MeshInstance3D puff = _smoke[i];
            float ang = i * (Mathf.Tau / _smoke.Count) + .4f;
            float rad = (.12f + smt * (_siegeShot ? 1.05f : .48f)) * (.75f + (i % 2) * .35f);
            float fwd = .16f + smt * (_siegeShot ? 1.95f : .95f) + (i / 6f) * .35f;
            puff.Position = new Vector3(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad + smt * .32f, -fwd);
            float size = (.14f + smt * .46f) * (_siegeShot ? 1.45f : .72f);
            puff.Scale = Vector3.One * size;
        }
    }

    private void ClearShot() { _shotTarget = null; if (_fireRoot != null) _fireRoot.Visible = false; }
    public override void _ExitTree()
    {
        if (!_ready || !GodotObject.IsInstanceValid(_unit)) return;
        _unit.StateChanged -= OnStateChanged;
    }
}
