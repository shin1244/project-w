using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// 건물은 서버가 보내준 식별자와 배치를 표시합니다. SideId는 접속한 플레이어 ID가 아닙니다.
public partial class Building : Node3D
{
    [Export] public uint BuildingType { get; set; }
    [Export] public float HealthBarHeight { get; set; } = 4.7f;
    // 발사 표시. 굵기·반지름은 카메라가 멀어질수록 비례해 커져 화면에서의 크기를 비슷하게 유지합니다.
    [Export] public float ShotWidth { get; set; } = .035f;
    [Export] public float ShotDuration { get; set; } = .09f;
    [Export] public float ImpactRadius { get; set; } // 0이면 착탄 효과를 표시하지 않습니다.
    public HealthBar HealthBar { get; private set; }
    public uint BuildingId { get; private set; }
    public uint SideId { get; private set; }
    public UnitState State { get; private set; }
    public bool HasServerState { get; private set; }
    public StatsSnapshot? Stats { get; set; }
    public int ConstructionPercent { get; private set; } = 100;
    public uint ConstructionOwnerId { get; set; }
    public bool IsUnderConstruction => ConstructionPercent < 100;
    // 안개 잔상: 시야를 잃은 적 건물의 마지막 모습. 클릭·선택·공격 대상이 되지 않습니다.
    public bool IsGhost { get; private set; }
    // 한 번이라도 시야에 들어왔는지. 본 적 없는 건물은 잔상을 남기지 않습니다.
    public bool HasBeenSeen { get; private set; }
    public void MarkSeen() => HasBeenSeen = true;
    public bool IsDefense => BuildingType is BuildingCatalog.TownHall or BuildingCatalog.Fortress or BuildingCatalog.Tower;
    public IReadOnlyList<uint> ProductionQueue { get; private set; } = Array.Empty<uint>();
    public IReadOnlyList<ProductionJob> ProductionJobs { get; private set; } = Array.Empty<ProductionJob>();
    public int ProductionPercent { get; private set; }
    public bool IsProducer => BuildingType is BuildingCatalog.TownHall or BuildingCatalog.Barracks or BuildingCatalog.Workshop;
    // 생산·연구하는 건물입니다. 이 건물의 톱니·해머·연기·불꽃은 일할 때만 움직입니다(SetWorking).
    public bool IsWorkplace => IsProducer || BuildingType is BuildingCatalog.Forge or BuildingCatalog.ResearchLab;
    public bool IsWorking { get; private set; } = true;
    public RallySnapshot? Rally { get; internal set; }
    public uint TunnelPartner { get; internal set; } // 땅굴만: 서버 TUNNEL_LINK의 짝 ID, 없으면 0.
    public PumpStaff? Staff { get; internal set; } // 시추탑·석탄 시추기만: 서버 PUMP_STAFF, 받기 전에는 null.
    public bool CanTrain(uint type) => BuildingType == BuildingCatalog.TownHall ? type == 0 :
        BuildingType == BuildingCatalog.Barracks && UnitCatalog.IsBarracksUnit(type) ||
        BuildingType == BuildingCatalog.Workshop && UnitCatalog.IsWorkshopUnit(type);

    private const int HangarOpenPercent = 85;
    private bool ReadyToDispatch => ProductionQueue.Count > 0 && ProductionPercent >= HangarOpenPercent;

    public bool ApplyProduction(ProductionSnapshot snapshot)
    {
        ProductionJob[] jobs = snapshot.Jobs;
        if (ProductionPercent == snapshot.Percent && ProductionJobs.SequenceEqual(jobs)) return false;
        // 첫 작업이 끝나 다음 작업으로 넘어가거나 대기열이 비면 완료 반짝임을 한 번 보여 줍니다.
        bool completed = _productionSeen && ProductionJobs.Count > 0 &&
            (jobs.Length == 0 || jobs[0].Id != ProductionJobs[0].Id);
        bool wasOpening = ReadyToDispatch;
        _productionSeen = true;
        ProductionPercent = snapshot.Percent;
        ProductionQueue = jobs.Select(job => job.UnitType).ToArray();
        ProductionJobs = jobs;
        if (_shutter != null && wasOpening != ReadyToDispatch)
        {
            if (ReadyToDispatch) _shutter.Play("open");
            else _shutter.PlayBackwards("open");
        }
        UpdateProgressRing();
        if (completed && IsInsideTree()) FlashProgressRing();
        return true;
    }
    public Func<uint, Node3D> ResolveFocus { get; set; }
    public event Action<UnitState, bool> StateChanged;
    private Node3D _turret;
    private Node3D _ballista;
    private Node3D _cradle;
    private Marker3D[] _barrels;
    private Node3D _recoiling;
    private Marker3D _muzzle;
    private Vector3 _restPosition;
    private Tween _recoil;
    private MeshInstance3D _selection;
    private uint _localTeam;
    private TeamMaterials _teamMaterials;
    private ModelOutline _outline;
    private HitReaction _hit;
    private BuildingFogReveal _fogReveal;
    public bool IsFogRevealed => _fogReveal?.Enabled ?? false;
    private Node3D _visual;
    private bool _completedVisualVisible, _completedTurretVisible;
    private CollisionShape3D _selectionShape;
    private Shape3D _completedShape;
    private Transform3D _completedShapeTransform;
    private ConstructionSite _constructionSite;
    private Marker3D _entrance;
    private Vector3 _entranceOffset;
    private readonly HashSet<MeshInstance3D> _shotEffects = new();
    // 생산 진행 고리: 건물 위에 떠서 대기열 첫 작업의 진행률을 황동 조각으로 보여 줍니다.
    private Node3D _progressRing;
    private readonly List<MeshInstance3D> _progressSegments = new();
    private ShaderMaterial _progressMaterial;
    private bool _productionSeen;
    private AnimationPlayer _shutter;
    private Tween _progressFlash;
    private readonly List<(StandardMaterial3D Material, bool Banner, int Seed)> _propaganda = new();
    private readonly List<Node> _workParts = new();
    private bool _workApplied;
    private bool _workBeforeGhost = true;

    public override void _Ready()
    {
        HealthBar = HealthBar.Attach(this, HealthBarHeight, 76);
        _visual = GetNode<MeshInstance3D>("Visual");
        _completedVisualVisible = _visual.Visible;
        if (BuildingType == BuildingCatalog.Barracks)
        {
            _shutter = _visual.GetNode<AnimationPlayer>("Shutter");
            if (ReadyToDispatch) _shutter.Play("open");
        }
        ContactShadow.Attach(this, (MeshInstance3D)_visual);
        _teamMaterials = new TeamMaterials((MeshInstance3D)_visual);
        _teamMaterials.Apply(SideId, _localTeam);
        foreach (Node part in _visual.FindChildren("*", "", true, false))
            if (part is SpinningPart or ReciprocatingPart or CpuParticles3D) _workParts.Add(part);
        _turret = GetNodeOrNull<Node3D>("Turret");
        _outline = new ModelOutline(_visual, _turret);
        _outline.ApplyNeutral();
        // Brick and iron: the outline flashes and chips fly.
        _hit = new HitReaction(_visual, _outline.Meshes, metal: true, puffHeight: HealthBarHeight * .4f);
        _completedTurretVisible = _turret?.Visible ?? false;
        _ballista = GetNodeOrNull<Node3D>("Turret/Ballista");
        _muzzle = GetNodeOrNull<Marker3D>("Turret/Muzzle") ?? GetNodeOrNull<Marker3D>("Muzzle");
        _cradle = _turret?.GetNodeOrNull<Node3D>("Cradle");
        if (_cradle != null)
            _barrels = new[] { _cradle.GetNode<Marker3D>("Left/Muzzle"), _cradle.GetNode<Marker3D>("Right/Muzzle") };
        _entrance = GetNodeOrNull<Marker3D>("Entrance");
        if (_entrance != null) _entranceOffset = _entrance.Position;
        _selectionShape = GetNodeOrNull<CollisionShape3D>("SelectionArea/CollisionShape3D");
        if (_selectionShape != null)
        {
            _completedShape = _selectionShape.Shape;
            _completedShapeTransform = _selectionShape.Transform;
        }
        if (IsProducer) CreateProgressRing();
        AddPropaganda();
        AddSearchlightBeam();
        SetProcess(BuildingId != 0);
        if (IsUnderConstruction) UpdateConstructionVisuals();
    }

    // HQ·격납고 앞면의 진영색 포스터와 현수막. 글자는 가상 문자 글리프다(PropagandaPoster).
    // Visual의 자식이라 카메라 쪽 회전과 공사 중 숨김을 그대로 따른다. 앞면은 -Z다.
    private void AddPropaganda()
    {
        if (BuildingType is not (BuildingCatalog.TownHall or BuildingCatalog.Barracks)) return;
        bool hall = BuildingType == BuildingCatalog.TownHall;
        // Visual 배율이 건물마다 달라(HQ 1.75, 격납고 1.33/1.5) 로컬 좌표로 맞춘다.
        (Vector3 At, Vector2 Size, bool Banner, int Seed)[] pieces = hall
            ? new[]
            {
                (new Vector3(-1.08f, .92f, -1.63f), new Vector2(.423f, .654f), false, 11),
                (new Vector3(1.08f, .92f, -1.63f), new Vector2(.423f, .654f), false, 23),
                (new Vector3(0, 1.72f, -1.63f), new Vector2(1.67f, .271f), true, 5)
            }
            : new[]
            {
                (new Vector3(-.91f, .62f, -.594f), new Vector2(.185f, .30f), false, 31),
                (new Vector3(.91f, .62f, -.594f), new Vector2(.185f, .30f), false, 41)
            };
        foreach ((Vector3 at, Vector2 size, bool banner, int seed) in pieces)
        {
            MeshInstance3D piece = PropagandaPoster.Create(size, banner, seed, out StandardMaterial3D material);
            piece.Position = at;
            piece.Rotation = new Vector3(0, Mathf.Pi, 0); // QuadMesh는 +Z를 보므로 앞면(-Z)으로 돌린다.
            _visual.AddChild(piece);
            _propaganda.Add((material, banner, seed));
        }
        RefreshPropaganda();
    }

    private void RefreshPropaganda()
    {
        bool friendly = SideId == 0 || _localTeam == 0 || SideId == _localTeam;
        foreach ((StandardMaterial3D material, bool banner, int seed) in _propaganda)
            PropagandaPoster.SetTeam(material, banner, seed, friendly);
    }

    // 감시탑 탐조등은 이미 천천히 돌고, 요새에도 같은 탐조등을 얹는다. 빛줄기는 옅은 가스등 원뿔이다.
    private void AddSearchlightBeam()
    {
        if (BuildingType is not (BuildingCatalog.Tower or BuildingCatalog.Fortress)) return;
        var light = _visual.GetNodeOrNull<MeshInstance3D>("Searchlight");
        if (light == null)
        {
            light = new SpinningPart
            {
                Name = "Searchlight",
                Mesh = GD.Load<Mesh>("res://buildings/meshes/TowerSearchlight.res"),
                Position = new Vector3(-.95f, 3.72f, -.95f),
                Scale = Vector3.One * 1.5f,
                Speed = .45f
            };
            _visual.AddChild(light);
        }
        var beam = new MeshInstance3D
        {
            Name = "SearchlightBeam",
            Position = new Vector3(0, -.71f, 2.35f),
            Rotation = new Vector3(Mathf.Pi / 2 + .35f, 0, 0),
            Mesh = new CylinderMesh
            {
                TopRadius = .75f, BottomRadius = .07f, Height = 5f,
                RadialSegments = 24, Rings = 1, CapTop = false, CapBottom = false
            },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                AlbedoColor = new Color("ffd37a", .035f)
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        light.AddChild(beam);
    }

    private void CreateProgressRing()
    {
        _progressMaterial = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = "shader_type spatial;\nrender_mode unshaded, depth_test_disabled, depth_draw_never, cull_disabled;\n" +
                    "uniform vec4 color : source_color = vec4(0.83, 0.71, 0.37, 0.92);\n" +
                    "void fragment() { ALBEDO = color.rgb; ALPHA = color.a; }"
            },
            RenderPriority = 126
        };
        // 굴뚝·돔에 가리지 않게 카메라 쪽을 향한 세로 고리로 세운다.
        float front = GetMeta("footprint").AsVector2I().Y * .5f + .6f;
        _progressRing = new Node3D { Name = "ProductionProgressRing", Visible = false,
            Position = new Vector3(0, HealthBarHeight - 1.1f, -front), Rotation = new Vector3(-.55f, 0, 0) };
        const int segments = 24;
        for (int i = 0; i < segments; i++)
        {
            float angle = i * Mathf.Tau / segments;
            var segment = new MeshInstance3D
            {
                Name = $"Segment{i}",
                Position = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0) * 1.3f,
                Rotation = new Vector3(0, 0, -angle),
                Mesh = new BoxMesh { Size = new Vector3(.34f, .12f, .16f) },
                MaterialOverride = _progressMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _progressRing.AddChild(segment);
            _progressSegments.Add(segment);
        }
        AddChild(_progressRing);
        UpdateProgressRing();
    }

    private void UpdateProgressRing()
    {
        if (_progressRing == null) return;
        bool active = ProductionQueue.Count > 0 && !IsUnderConstruction;
        _progressRing.Visible = active;
        if (!active) return;
        int lit = Mathf.Clamp(Mathf.CeilToInt(ProductionPercent / 100f * _progressSegments.Count),
            ProductionPercent > 0 ? 1 : 0, _progressSegments.Count);
        for (int i = 0; i < _progressSegments.Count; i++) _progressSegments[i].Visible = i < lit;
    }

    private void FlashProgressRing()
    {
        if (_progressRing == null) return;
        _progressFlash?.Kill();
        _progressRing.Visible = true;
        foreach (MeshInstance3D segment in _progressSegments) segment.Visible = true;
        _progressRing.Scale = Vector3.One;
        _progressMaterial.SetShaderParameter("color", new Color("ffe9a8", 1));
        _progressFlash = CreateTween();
        _progressFlash.SetParallel();
        _progressFlash.TweenProperty(_progressRing, "scale", Vector3.One * 1.45f, .45)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _progressFlash.TweenMethod(Callable.From<float>(alpha =>
            _progressMaterial.SetShaderParameter("color", new Color("ffe9a8", alpha))), 1f, 0f, .45);
        _progressFlash.Chain().TweenCallback(Callable.From(() =>
        {
            _progressRing.Scale = Vector3.One;
            _progressMaterial.SetShaderParameter("color", new Color("d4b45f", .92f));
            UpdateProgressRing();
        }));
    }

    // 서버 건물만 BuildingManager가 부릅니다. 미리보기처럼 부르지 않은 건물은 계속 움직입니다.
    // 처음에는 바로 맞추고, 그 뒤로는 톱니가 서서히 서고 해머는 내리치던 것을 마치며 연기는 남은 것이 흩어집니다.
    public void SetWorking(bool working)
    {
        if (_workApplied && IsWorking == working) return;
        bool instant = !_workApplied;
        _workApplied = true;
        IsWorking = working;
        foreach (Node part in _workParts)
            switch (part)
            {
                case SpinningPart gear: gear.SetRunning(working, instant); break;
                case ReciprocatingPart hammer: hammer.SetRunning(working, instant); break;
                case CpuParticles3D smoke:
                    // 다시 켤 때 미리 채운 연기가 한꺼번에 나타나지 않고 굴뚝에서 피어오르게 합니다.
                    if (!instant) smoke.Preprocess = 0;
                    smoke.Emitting = working;
                    break;
            }
    }

    public void SetSelected(bool selected)
    {
        HealthBar?.SetSelected(selected);
        if (_selection == null && selected)
        {
            Vector2I footprint = GetMeta("footprint").AsVector2I();
            float radius = new Vector2(footprint.X, footprint.Y).Length() * .5f + .08f;
            _selection = new MeshInstance3D
            {
                Name = "SelectionRing",
                Position = new Vector3(0, .045f, 0),
                Mesh = new TorusMesh { InnerRadius = radius, OuterRadius = radius + .045f, Rings = 48, RingSegments = 8 },
                MaterialOverride = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    AlbedoColor = new Color("63e88a")
                },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_selection);
        }
        if (_selection != null) _selection.Visible = selected;
    }

    public void SetFogRevealed(bool revealed)
    {
        if (revealed && _fogReveal == null)
        {
            _fogReveal = new BuildingFogReveal();
            _fogReveal.Include(_visual);
            _fogReveal.Include(_turret);
            _fogReveal.Include(_constructionSite);
        }
        _fogReveal?.SetEnabled(revealed);
    }

    // 잔상 전환. 실제 건물로 돌아오면 선택 영역·체력바·가동 연출을 되살립니다.
    public void SetGhost(bool ghost)
    {
        if (IsGhost == ghost) return;
        IsGhost = ghost;
        if (ghost)
        {
            _workBeforeGhost = IsWorking;
            SetSelected(false);
            StopAttackEffects();
            SetWorking(false);
            if (_progressRing != null) _progressRing.Visible = false;
        }
        else SetWorking(_workBeforeGhost);
        if (_selectionShape != null) _selectionShape.Disabled = ghost;
        if (ghost || _fogReveal != null)
        {
            SetFogRevealed(ghost);
            _fogReveal?.SetGhost(ghost);
        }
        if (!ghost) UpdateProgressRing();
    }

    public void ApplyServerState(UnitState state)
    {
        if (!IsDefense || state.Activity is not (UnitActivity.Idle or UnitActivity.Attack) ||
            state.Carrying != 0 || state.CarryType != ResourceType.Wood) return;
        // 접속 스냅샷의 누적 발사 횟수로 지난 공격을 재생하지 않습니다.
        bool fired = !IsUnderConstruction && HasServerState && state.SwingSequence != State.SwingSequence;
        State = state;
        HasServerState = true;
        FaceCamera();
        Node3D target = FaceTarget();
        if (fired) PlayShot(target);
        StateChanged?.Invoke(state, fired);
    }

    public override void _Process(double delta)
    {
        FaceCamera();
        if (_turret != null && !IsGhost) FaceTarget();
    }

    // 직교 카메라는 모든 건물에 같은 시선 방향을 사용합니다. 이동/줌에는 회전하지 않습니다.
    public static float ViewYaw(Basis cameraBasis) => Mathf.Atan2(-cameraBasis.Z.X, -cameraBasis.Z.Z);

    private void FaceCamera()
    {
        if (BuildingId == 0 || _visual == null) return;
        Camera3D camera = GetViewport().GetCamera3D();
        float yaw = camera == null ? Mathf.Pi : ViewYaw(camera.GlobalBasis);
        _visual.Rotation = new Vector3(0, yaw, 0);
        if (_turret != null && (!HasServerState || State.Activity != UnitActivity.Attack || State.FocusId == 0))
        {
            _turret.Rotation = new Vector3(0, yaw, 0);
            if (_cradle != null) _cradle.Rotation = Vector3.Zero;
        }
    }

    private Node3D FaceTarget()
    {
        if (IsUnderConstruction || State.Activity != UnitActivity.Attack || State.FocusId == 0) return null;
        Node3D target = ResolveFocus?.Invoke(State.FocusId);
        if (!GodotObject.IsInstanceValid(target) || !target.IsInsideTree() ||
            target.IsQueuedForDeletion() || target is Unit { IsDying: true }) return null;
        if (_turret == null) return target; // 돌릴 포탑이 없으면 궤적의 대상만 찾습니다.
        Vector3 aim = target.GlobalPosition;
        aim.Y = _turret.GlobalPosition.Y;
        if (aim.DistanceSquaredTo(_turret.GlobalPosition) > .0001f) _turret.LookAt(aim);
        if (_cradle != null)
        {
            // HQ 포신은 회전대의 황동 테두리에 닿는 각도까지만 내린다.
            Vector3 offset = target.GlobalPosition + Vector3.Up - _cradle.GlobalPosition;
            float pitch = Mathf.Atan2(offset.Y, new Vector2(offset.X, offset.Z).Length());
            _cradle.Rotation = new Vector3(Mathf.Clamp(pitch, -.55f, .3f), 0, 0);
        }
        return target;
    }

    private void PlayShot(Node3D target)
    {
        if (IsUnderConstruction) return;
        // 같은 서버 발사 번호는 재접속 후에도 같은 포신을 가리킨다.
        Marker3D muzzle = _barrels == null ? _muzzle : _barrels[State.SwingSequence % 2];
        if (_recoiling != null)
        {
            _recoil?.Kill();
            _recoiling.Position = _restPosition;
        }
        _recoiling = _barrels == null ? _ballista : muzzle.GetParent<Node3D>();
        if (_recoiling != null)
        {
            _restPosition = _recoiling.Position;
            _recoiling.Position += Vector3.Back * .15f;
            _recoil = CreateTween();
            _recoil.TweenProperty(_recoiling, "position", _restPosition, .22).SetTrans(Tween.TransitionType.Quad);
        }
        if (target == null || muzzle == null) return;

        // 서버는 즉시 피해를 적용합니다. 짧은 궤적은 발사 피드백만 표시합니다.
        Vector3 start = muzzle.GlobalPosition;
        if (_barrels != null)
        {
            var flash = ShotEffect("MuzzleFlash", new SphereMesh { Radius = .37f, Height = .74f,
                RadialSegments = 10, Rings = 5 }, new Color("ffd37a"));
            flash.GlobalPosition = start;
            flash.CreateTween().TweenProperty(flash, "scale", Vector3.One * .05f, ShotDuration);
        }
        Vector3 end = target.GlobalPosition + Vector3.Up;
        float distance = start.DistanceTo(end);
        if (distance < .01f) return;
        float zoom = Mathf.Max(1, (GetViewport().GetCamera3D()?.Size ?? 0) / 40f);
        float width = ShotWidth * zoom;
        var trace = ShotEffect("ShotTrace", new BoxMesh { Size = new Vector3(width, width, distance) }, new Color("ffd27b"));
        trace.GlobalPosition = (start + end) * .5f;
        trace.LookAt(end);
        if (ImpactRadius <= 0) return;
        float radius = ImpactRadius * zoom;
        var impact = ShotEffect("ShotImpact", new SphereMesh { Radius = radius, Height = radius * 2 }, new Color("fff0c2"));
        impact.GlobalPosition = end;
        impact.Scale = Vector3.One * .4f;
        impact.CreateTween().TweenProperty(impact, "scale", Vector3.One, ShotDuration)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
    }

    // 발사 효과 하나를 붙이고 ShotDuration 동안 흐려지게 한 뒤 지웁니다.
    private MeshInstance3D ShotEffect(string name, Mesh mesh, Color color)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = color
        };
        var effect = new MeshInstance3D
        {
            Name = name, Mesh = mesh, MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(effect);
        _shotEffects.Add(effect);
        Tween fade = effect.CreateTween();
        fade.TweenProperty(material, "albedo_color:a", 0f, ShotDuration).SetEase(Tween.EaseType.In);
        fade.TweenCallback(Callable.From(() =>
        {
            _shotEffects.Remove(effect);
            effect.QueueFree();
        }));
        return effect;
    }

    public void ApplyConstruction(int percent)
    {
        if (percent < 0 || percent > 100 || percent == ConstructionPercent) return;
        ConstructionPercent = percent;
        if (IsNodeReady()) UpdateConstructionVisuals();
    }

    private void UpdateConstructionVisuals()
    {
        if (IsUnderConstruction)
        {
            StopAttackEffects();
            _visual.Hide();
            _turret?.Hide();
            if (_constructionSite == null)
            {
                _constructionSite = ConstructionSite.Create(GetMeta("footprint").AsVector2I());
                AddChild(_constructionSite);
                _fogReveal?.Include(_constructionSite);
            }
            _constructionSite.SetPercent(ConstructionPercent);
            _constructionSite.Show();
            _constructionSite.SetProcess(true);
            if (_selectionShape != null)
            {
                Vector2I footprint = GetMeta("footprint").AsVector2I();
                if (_selectionShape.Shape == _completedShape)
                    _selectionShape.Shape = new BoxShape3D
                    {
                        Size = new Vector3(footprint.X, ConstructionSite.SelectionHeight, footprint.Y)
                    };
                _selectionShape.Transform = new Transform3D(Basis.Identity, Vector3.Up * (ConstructionSite.SelectionHeight * .5f));
            }
            HealthBar.SetWorldHeight(ConstructionSite.HealthHeight);
            UpdateProgressRing();
        }
        else
        {
            _visual.Visible = _completedVisualVisible;
            if (_turret != null) _turret.Visible = _completedTurretVisible;
            _constructionSite?.Hide();
            _constructionSite?.SetProcess(false);
            if (_selectionShape != null)
            {
                _selectionShape.Shape = _completedShape;
                _selectionShape.Transform = _completedShapeTransform;
            }
            HealthBar.SetWorldHeight(HealthBarHeight);
            UpdateProgressRing();
            // 누적 발사 번호는 공사 중에도 갱신했습니다. 완성 통지만으로 발사를 재생하지 않습니다.
            FaceCamera();
        }
    }

    private void StopAttackEffects()
    {
        _recoil?.Kill();
        _recoil = null;
        if (_recoiling != null) _recoiling.Position = _restPosition;
        _recoiling = null;
        foreach (MeshInstance3D effect in _shotEffects)
            if (GodotObject.IsInstanceValid(effect))
            {
                effect.Hide();
                RemoveChild(effect);
                effect.QueueFree();
            }
        _shotEffects.Clear();
    }

    public override void _ExitTree()
    {
        _recoil?.Kill();
        _progressFlash?.Kill();
        _progressMaterial?.Dispose();
        foreach ((StandardMaterial3D material, _, _) in _propaganda) material.Dispose();
        _shotEffects.Clear();
        _fogReveal?.Dispose();
        _fogReveal = null;
        _teamMaterials?.Dispose();
        _teamMaterials = null;
        _outline?.Dispose();
        _outline = null;
    }

    public void ApplyHealth(HealthSnapshot health)
    {
        HealthBar.Apply(health.Current, health.Maximum);
        _hit?.Observe(health.Current);
    }

    public void ApplySnapshot(uint id, uint sideId, float x, float z, float yaw)
    {
        BuildingId = id;
        GlobalPosition = new Vector3(x, 0, z);
        // 서버의 충돌은 yaw와 무관한 X/Z 사각형입니다. 외형만 카메라 쪽으로 돌립니다.
        GlobalRotation = Vector3.Zero;
        if (_entrance != null) _entrance.Position = new Basis(Vector3.Up, yaw) * _entranceOffset;
        SetProcess(true);
        FaceCamera();
        FaceTarget();
        if (SideId == sideId) return;
        SideId = sideId;
        _teamMaterials?.Apply(SideId, _localTeam);
        RefreshPropaganda();
        _fogReveal?.RefreshColors();
    }

    public void SetLocalTeam(uint team)
    {
        _localTeam = team;
        _teamMaterials?.Apply(SideId, _localTeam);
        RefreshPropaganda();
        _fogReveal?.RefreshColors();
    }
}
