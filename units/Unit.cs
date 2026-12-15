using Godot;
using System;

public partial class Unit : Node3D
{
    // UnitCatalog의 서버 타입 번호. 용병·미니언·영웅은 각자 별도 타입을 사용한다.
    [Export] public uint UnitType { get; set; }
    [Export] public float HealthBarHeight { get; set; } = 2.4f;
    [Export] public bool AlwaysShowHealth { get; set; }
    // A larger model/picking capsule must not change the authoritative construction footprint.
    [Export] public float BodyRadius { get; set; }
    [Export] public NodePath AimNodePath { get; set; } = new("Visual");
    public HealthBar HealthBar { get; private set; }

    public uint UnitId { get; private set; }
    public uint OwnerId { get; private set; }
    // 소유권은 조종 가능 여부, 진영은 아군/적군 판정에 사용합니다. 미니언의 OwnerId는 0입니다.
    public uint Team { get; private set; }
    public UnitState State { get; private set; }
    public bool HasServerState { get; private set; }
    public StatsSnapshot? Stats { get; set; }
    public ManaSnapshot? Mana { get; set; }
    public WolfEffectSnapshot WolfEffects { get; set; }
    public GolemEffectSnapshot GolemEffects { get; set; }
    public MarshalEffectSnapshot MarshalEffects { get; set; }
    public uint EffectTick { get; set; }
    public SiegeSnapshot? Siege { get; private set; }
    public event Action<Unit> SiegeChanged;
    public KnightChargeSnapshot? KnightCharge { get; private set; }
    public event Action<Unit> KnightChargeChanged;
    // HEALING: the ally a quack doctor mends now (0: nobody).
    public uint HealingTargetId { get; private set; }
    public Node3D HealingTarget
    {
        get
        {
            Node3D target = HealingTargetId != 0 ? ResolveFocus?.Invoke(HealingTargetId) : null;
            return IsAvailable(target) && target.IsVisibleInTree() ? target : null;
        }
    }
    public Node3D KnightChargeTarget
    {
        get
        {
            Node3D target = KnightCharge is { Charging: true } charge ? ResolveFocus?.Invoke(charge.TargetId) : null;
            return IsAvailable(target) && target.IsVisibleInTree() ? target : null;
        }
    }
    public bool IsDying { get; private set; }
    public DeathCause DeathCause { get; private set; }
    public event Action<UnitState, bool> StateChanged;
    // 관리자가 조회 방법만 연결합니다. Unit은 자원/유닛/건물 목록을 직접 소유하지 않습니다.
    public Func<uint, Node3D> ResolveFocus { private get; set; }
    private bool _hasServerPosition;
    private Node3D _focusTarget;
    // Presentation can use the same visible target already resolved for facing.
    public Node3D ActionTarget => IsAvailable(_focusTarget) ? _focusTarget : null;
    private Tween _deathTween;
    private uint _localTeam;
    private TeamMaterials _teamMaterials;
    private bool _hero;
    private uint _localPlayer;
    // 영웅 체력바 색: 내 영웅, 아군, 적.
    // 머리 위 체력바 색은 편을 나타낸다(다른 AOS처럼): 내 것 초록, 아군 파랑, 적 빨강.
    public static readonly Color OwnHealth = new("7fd35b"), AllyHealth = new("4ea6ec"), EnemyHealth = new("e5544b");
    private ModelOutline _outline;
    // 미니언 발밑의 옅은 진영색 바닥 원. 선택 링(청록 토러스)보다 작고 옅어 편만 읽힌다.
    private MeshInstance3D _minionTeamDisc;
    private StandardMaterial3D _minionTeamDiscMaterial;
    // 노동자가 든 자원 표시: 손에 든 통나무·기름통은 줌아웃에서 작아 머리 위에 작은 마름모를 띄웁니다.
    private MeshInstance3D _carryIcon;
    private StandardMaterial3D _carryIconMaterial;
    // Main의 UnitRimLight가 비추는 렌더 층. 유닛 몸체 메시에만 켠다.
    public const uint RimLightLayer = 1u << 1;
    private HitReaction _hit;
    private bool _selected;
    private Vector3 _serverPosition;
    // 배치 검사는 50ms 늦은 표시 위치 대신 현재까지 수신한 서버 위치를 사용합니다.
    public Vector3 ServerPosition => _hasServerPosition ? _serverPosition : GlobalPosition;
    public float PlacementRadius { get; private set; }
    private bool _heavyOutline;
    private MeshInstance3D _contactShadow;
    private readonly PositionHistory _positions = new();

    public override void _Ready()
    {
        SetProcess(false);
        PlacementRadius = BodyRadius > 0 ? BodyRadius :
            GetNode<CollisionShape3D>("SelectionArea/CollisionShape3D").Shape switch
            {
                CapsuleShape3D capsule => capsule.Radius,
                CylinderShape3D cylinder => cylinder.Radius,
                _ => .6f
            };
        _contactShadow = ContactShadow.AttachUnit(this);
        // 크기와 겹침(docs/art-direction.md#크기와-겹침): 모델만 줄이고 체력바 높이를 따라 내린다.
        var visual = GetNode<Node3D>("Visual");
        float scale = UnitCatalog.ModelScale(UnitType);
        if (!Mathf.IsEqualApprox(scale, 1))
        {
            visual.Scale *= scale;
            HealthBarHeight *= scale;
        }
        _hero = UnitCatalog.IsHero(UnitType);
        // 체력바 위계: 영웅은 크고 늘 보이며, 수가 많은 미니언·병력은 작게.
        if (_hero) AlwaysShowHealth = true;
        HealthBar = _hero ? HealthBar.Attach(this, HealthBarHeight, 66, 9)
            : UnitCatalog.IsMinion(UnitType) ? HealthBar.Attach(this, HealthBarHeight, 34, 5)
            : UnitCatalog.IsTrainable(UnitType) ? HealthBar.Attach(this, HealthBarHeight, 42, 6)
            : HealthBar.Attach(this, HealthBarHeight);
        if (UnitCatalog.IsMinion(UnitType)) AddMinionTeamDisc();
        if (UnitType == UnitCatalog.Worker) AddCarryIcon();
        _teamMaterials = new TeamMaterials(visual);
        // 영웅은 다른 AOS처럼 진영색 없이 영웅마다 고유색을 입는다.
        if (_hero) _teamMaterials.ApplyColor(UnitCatalog.HeroColor(UnitType));
        _outline = new ModelOutline(visual);
        // 뒤 위쪽에서 비추는 따뜻한 역광(Main의 UnitRimLight)은 이 층의 메시만 밝힌다. 경기 줌에서도 어깨·투구·포신
        // 가장자리가 옆 기체와 구분된다.
        foreach (MeshInstance3D mesh in _outline.Meshes) mesh.Layers |= RimLightLayer;
        bool machine = UnitCatalog.IsMechanical(UnitType);
        // Clockwork minions are tin: hits throw sparks, but they keep the light squash of small units.
        _hit = new HitReaction(GetNode<Node3D>("Visual"), _outline.Meshes, machine || UnitCatalog.IsMinion(UnitType),
            machine ? .025f : .06f, HealthBarHeight * .5f);
        if (UnitCatalog.IsHeavyMachine(UnitType)) AddMachineWeight(scale);
        RefreshTeamPresentation();
    }

    // 기체는 발밑 접지 그림자·걸음 먼지와 건물만큼 굵은 테두리로 무게를 보인다(docs/art-direction.md#크기와-겹침).
    private void AddMachineWeight(float scale)
    {
        (float radius, float stride) = UnitType switch
        {
            UnitCatalog.SteamArtillery => (1.6f, .55f),
            UnitCatalog.Knight => (.95f, .45f),
            _ => (.8f, .4f)
        };
        AddChild(new MachineWeight { Name = "MachineWeight", Radius = radius * scale, Stride = stride });
        _heavyOutline = true;
    }

    private void AddMinionTeamDisc()
    {
        _minionTeamDiscMaterial = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        _minionTeamDisc = new MeshInstance3D
        {
            Name = "MinionTeamDisc",
            Visible = false,
            Position = new Vector3(0, .03f, 0),
            Mesh = new CylinderMesh
            {
                TopRadius = .5f, BottomRadius = .5f, Height = .02f,
                RadialSegments = 24, Rings = 1
            },
            MaterialOverride = _minionTeamDiscMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_minionTeamDisc);
    }

    private void AddCarryIcon()
    {
        _carryIconMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            NoDepthTest = true
        };
        _carryIcon = new MeshInstance3D
        {
            Name = "CarryIcon",
            Visible = false,
            Position = new Vector3(0, HealthBarHeight + .9f, 0),
            Rotation = new Vector3(-.55f, 0, Mathf.Pi / 4),
            Mesh = new BoxMesh { Size = new Vector3(.3f, .3f, .04f) },
            MaterialOverride = _carryIconMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_carryIcon);
    }

    private void UpdateCarryIcon()
    {
        if (_carryIcon == null) return;
        _carryIcon.Visible = !IsDying && HasServerState && State.Carrying > 0 &&
            State.Activity != UnitActivity.Inside;
        // 목재는 통나무 갈색, 기름은 마법 공학 청록으로 갈립니다.
        _carryIconMaterial.AlbedoColor = State.CarryType == ResourceType.Oil
            ? new Color("5fe3d0") : new Color("c98a4a");
    }

    public void ApplyHealth(HealthSnapshot health)
    {
        if (IsDying) return;
        HealthBar.Apply(health.Current, health.Maximum);
        _hit?.Observe(health.Current);
    }

    // 공격자가 가만히 있어도 대상의 보간된 화면 위치를 따라 바라봅니다.
    public override void _Process(double delta) => FaceActionTarget(delta);

    public override void _ExitTree()
    {
        // 맵 재설정/게임 종료로 연출이 중단되어도 콜백과 모델 참조를 남기지 않습니다.
        if (GodotObject.IsInstanceValid(_deathTween))
        {
            _deathTween.Kill();
            _deathTween.Dispose();
        }
        _deathTween = null;
        _teamMaterials?.Dispose();
        _teamMaterials = null;
        _outline?.Dispose();
        _outline = null;
        _minionTeamDiscMaterial?.Dispose();
        _minionTeamDiscMaterial = null;
        _minionTeamDisc = null;
        _carryIconMaterial?.Dispose();
        _carryIconMaterial = null;
        _carryIcon = null;
    }

    public void Initialize(uint unitId, uint ownerId, uint team)
    {
        if (UnitId != unitId || OwnerId != ownerId || Team != team)
        {
            Mana = null;
            Siege = null;
            SiegeChanged?.Invoke(this);
            KnightCharge = null;
            KnightChargeChanged?.Invoke(this);
            HealingTargetId = 0;
            DeathCause = DeathCause.None;
        }
        UnitId = unitId;
        OwnerId = ownerId;
        Team = team;
        RefreshTeamPresentation();
    }

    // localPlayer는 체력바의 "내 것" 색에만 쓴다. 관전자는 0이다.
    public void SetLocalTeam(uint team, uint localPlayer = 0)
    {
        _localTeam = team;
        _localPlayer = localPlayer;
        RefreshTeamPresentation();
    }

    private void RefreshTeamPresentation()
    {
        // 모든 유닛의 체력바가 편을 보여 준다. 중립(정글)과 편을 받기 전에는 남은 체력 색(초록·노랑·빨강)이다.
        HealthBar?.SetFill(Team == 0 || _localTeam == 0 ? null
            : _localPlayer != 0 && OwnerId == _localPlayer ? OwnHealth
            : Team == _localTeam ? AllyHealth : EnemyHealth);
        if (!_hero) _teamMaterials?.Apply(Team, _localTeam);
        if (_minionTeamDisc != null)
        {
            // 관전자는 DisplayTeam=1로 들어와 1팀 파랑·2팀 빨강이 된다.
            _minionTeamDisc.Visible = !IsDying && Team != 0 && _localTeam != 0;
            Color team = Team == _localTeam ? TeamMaterials.FriendlyColor : TeamMaterials.EnemyColor;
            _minionTeamDiscMaterial.AlbedoColor = new Color(team.R, team.G, team.B, .32f);
        }
        // 테두리는 진영과 무관하게 모든 유닛이 같은 검은 테두리다.
        if (IsDying) _outline?.Clear();
        else if (_heavyOutline) _outline?.ApplyHeavyUnit();
        else _outline?.ApplyUnit();
    }

    // UNIT 스냅샷은 즉시 배치하고 이전 보간 이력을 버립니다.
    public void ApplyServerPosition(float x, float z)
    {
        if (IsDying) return;
        _serverPosition = new Vector3(x, 0f, z);
        _positions.Clear();
        ApplyDisplayPosition(_serverPosition);
    }

    public void BufferServerPosition(float x, float z)
    {
        if (!IsDying) _serverPosition = new Vector3(x, 0f, z);
    }

    public void CapturePosition(long tick) => _positions.Add(tick, _serverPosition);

    public bool RenderPosition(double tick, double delta = 0)
    {
        if (IsDying) return false;
        Vector3 next = _positions.Sample(tick, _serverPosition);
        if (next == GlobalPosition) return false;
        ApplyDisplayPosition(next, delta);
        return true;
    }

    // 루트 전체를 보간해 선택 영역·체력바·대상 표시가 모델과 같은 위치를 따르게 합니다.
    private void ApplyDisplayPosition(Vector3 next, double delta = 0)
    {
        Vector3 direction = next - GlobalPosition;
        direction.Y = 0f;
        GlobalPosition = next;

        // 이동식 포격차는 추적 중에도 보행 차체를 이동 방향으로 향하게 하고, 아래에서 포탑만 표적에 맞춥니다.
        bool mobileArtillery = UnitType == UnitCatalog.SteamArtillery && Siege?.Mode is null or SiegeMode.Mobile;
        // 첫 스폰은 제외하고, 움직였을 때만 모델의 정면(-Z)을 이동 방향으로 돌립니다.
        if (_hasServerPosition && (State.Activity is UnitActivity.Idle or UnitActivity.Guard || mobileArtillery)
            && direction.LengthSquared() > 0.000001f)
        {
            TurnToward(GetNode<Node3D>("Visual"), direction, delta);
        }

        _hasServerPosition = true;
        FaceActionTarget(delta);
    }

    public void ApplyServerState(UnitState state)
    {
        if (IsDying || (UnitType != UnitCatalog.Worker && state.CarryType != ResourceType.Wood)) return;
        // 첫 스냅샷의 과거 공격은 재생하지 않습니다. 이후 번호가 바뀔 때만 한 번 재생합니다.
        bool swung = HasServerState && state.SwingSequence != State.SwingSequence;
        if (state.FocusId != State.FocusId) _focusTarget = null;
        bool wasInside = State.Activity == UnitActivity.Inside;
        State = state;
        HasServerState = true;
        // A worker inside a derrick leaves the world until it comes back out.
        if ((state.Activity == UnitActivity.Inside) != wasInside) Visible = state.Activity != UnitActivity.Inside;
        UpdateCarryIcon();
        SetProcess(state.Activity != UnitActivity.Idle && state.FocusId != 0 || HealingTargetId != 0);
        ResolveFocusTarget(); // 대상을 해석해 공격 연출이 바로 표적을 알 수 있게 합니다. 회전은 프레임에서 합니다.
        if (swung && IsVisibleInTree() && SoundBank.Swing(UnitType, state.Activity) is string sound) Sfx.At(sound, GlobalPosition);
        StateChanged?.Invoke(state, swung);
    }

    public void ApplySiege(SiegeSnapshot snapshot)
    {
        if (IsDying || UnitType != UnitCatalog.SteamArtillery || snapshot.UnitId != UnitId || Siege == snapshot) return;
        Siege = snapshot;
        SiegeChanged?.Invoke(this);
    }

    public void ApplyKnightCharge(KnightChargeSnapshot snapshot)
    {
        if (IsDying || UnitType != UnitCatalog.Knight || snapshot.UnitId != UnitId || KnightCharge == snapshot) return;
        KnightCharge = snapshot;
        FaceActionTarget();
        KnightChargeChanged?.Invoke(this);
    }

    public void ApplyHealing(uint targetId)
    {
        HealingTargetId = IsDying ? 0 : targetId;
        SetProcess(State.Activity != UnitActivity.Idle && State.FocusId != 0 || HealingTargetId != 0);
    }

    // 방향 전환은 한 프레임에 꺾지 않고 빠르게 돌립니다. 90도는 약 80ms, 180도는 약 160ms 걸립니다.
    private const float TurnRate = 20f; // rad/s
    private static void TurnToward(Node3D node, Vector3 direction, double delta)
    {
        direction.Y = 0;
        if (direction.LengthSquared() <= .000001f) return;
        float desired = Mathf.Atan2(-direction.X, -direction.Z);
        Vector3 rotation = node.GlobalRotation;
        float diff = Mathf.Wrap(desired - rotation.Y, -Mathf.Pi, Mathf.Pi);
        float step = delta > 0 ? Mathf.Clamp(diff, -TurnRate * (float)delta, TurnRate * (float)delta) : diff;
        node.GlobalRotation = new Vector3(rotation.X, rotation.Y + step, rotation.Z);
    }

    private void ResolveFocusTarget()
    {
        if (!IsAvailable(_focusTarget) && State.FocusId != 0)
            _focusTarget = ResolveFocus?.Invoke(State.FocusId);
    }

    private void FaceActionTarget(double delta = 0)
    {
        if (!IsDying && KnightCharge is { } charge && charge.ActiveAt(EffectTick))
        {
            // The launched anchor is fixed. Turning toward a moving victim would bend a straight charge.
            Vector3 anchor = new(charge.Anchor.X, GlobalPosition.Y, charge.Anchor.Y);
            if (anchor.DistanceSquaredTo(GlobalPosition) > .000001f)
                TurnToward(GetNode<Node3D>(AimNodePath), anchor - GlobalPosition, delta);
            return;
        }
        if (!IsDying && (State.Activity == UnitActivity.Idle || State.FocusId == 0) && HealingTarget is Node3D patient)
        {
            // A healer that is not fighting turns to its patient; attacking keeps the attack target.
            Vector3 toward = patient.GlobalPosition - GlobalPosition;
            toward.Y = 0;
            if (toward.LengthSquared() > .000001f)
                TurnToward(GetNode<Node3D>(AimNodePath), toward, delta);
            return;
        }
        if (IsDying || State.Activity == UnitActivity.Idle || State.FocusId == 0) return;
        ResolveFocusTarget();
        // 대상이 늦게 스폰되면 다음 프레임에 다시 조회하고, 삭제되면 마지막 방향을 유지합니다.
        if (!IsAvailable(_focusTarget) || _focusTarget == this) return;
        Vector3 direction = _focusTarget.GlobalPosition - GlobalPosition;
        direction.Y = 0;
        if (direction.LengthSquared() > 0.000001f)
        {
            TurnToward(GetNode<Node3D>(AimNodePath), direction, delta);
        }
    }

    private static bool IsAvailable(Node3D node) => GodotObject.IsInstanceValid(node)
        && node.IsInsideTree() && !node.IsQueuedForDeletion() && node is not Unit { IsDying: true };

    // DEATH는 같은 틱의 REMOVE보다 먼저 오며 연출만 고릅니다. 사망 뒤의 늦은 원인은 무시합니다.
    public void ApplyDeathCause(DeathCause cause)
    {
        if (!IsDying) DeathCause = cause;
    }

    public Tween BeginDeath()
    {
        if (IsDying) return _deathTween;
        IsDying = true;
        _hit?.Stop();
        _outline?.Clear();
        Siege = null;
        SiegeChanged?.Invoke(this);
        KnightCharge = null;
        KnightChargeChanged?.Invoke(this);
        _positions.Clear();
        HealthBar.Clear();
        _contactShadow.Visible = false;
        if (_minionTeamDisc != null) _minionTeamDisc.Visible = false;
        if (_carryIcon != null) _carryIcon.Visible = false;
        SetProcess(false);
        _focusTarget = null;
        ResolveFocus = null;
        SetSelected(false);
        var area = GetNode<Area3D>("SelectionArea");
        area.CollisionLayer = 0;
        area.InputRayPickable = false;
        area.GetNode<CollisionShape3D>("CollisionShape3D").SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
        _deathTween = UnitDeathEffect.Play(this);
        return _deathTween;
    }

    public void SetSelected(bool selected)
    {
        _selected = selected && !IsDying;
        GetNode<MeshInstance3D>("SelectionRing").Visible = _selected;
        HealthBar?.SetSelected(selected && !IsDying);
    }
}
