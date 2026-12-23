using Godot;
using System.Collections.Generic;

// 로딩 화면 뒤에서 모든 유닛을 한 번씩 세우고, 때리고, 부순다(docs/game-modes.md#로비방과-로딩).
// 그래픽 카드가 쓸 파이프라인은 그 모양이 화면에 처음 그려질 때 만들어지고, 그동안 화면이 멈춘다. 경기 중에 처음 뽑은
// 유닛·첫 공격·첫 파괴마다 끊기던 것을 로딩 시간으로 옮긴다. 서버와 UnitManager의 유닛 목록은 모른다.
public partial class UnitWarmUp : Node3D
{
    // UnitCatalog의 타입 번호는 모두 이보다 작다. 장면이 있는 번호를 다 세우므로 새 유닛을 따로 적지 않아도 된다.
    private const uint TypeLimit = 500;
    private const int Columns = 10;
    private const float Spacing = 4;
    // 가장 늦게 맞는 공격(램머의 떨어뜨리기)과 가장 늦게 사라지는 파괴 연출이 끝날 때까지.
    private const double PlaySeconds = 1.6;
    // 아주 느린 컴퓨터에서도 경기 시작을 이보다 오래 붙잡지 않는다. 덜 준비된 유닛은 전처럼 처음 나올 때 만든다.
    private const double LongestSeconds = 20;
    private const double KeepInterval = .15;

    public UnitManager Units;
    public bool Finished { get; private set; }
    public float Progress => Finished ? 1 : (float)_next / (_types.Count + 1);

    private readonly List<uint> _types = new();
    private readonly List<Unit> _shown = new();
    // 유닛마다 새로 만드는 재질은 마지막 하나가 사라지면 파이프라인까지 함께 지워진다. 경기가 끝날 때까지 하나씩 붙잡아 둔다.
    // 연출이 제 재질을 Dispose해도 남도록 C# 목록이 아니라 엔진 배열에 담는다.
    private readonly Godot.Collections.Array<Material> _kept = new();
    private readonly HashSet<ulong> _keptIds = new();
    private Vector3 _center;
    private int _next, _placed;
    private double _played, _keepIn;
    private ulong _deadline;

    public override void _Ready()
    {
        // 경기 노드는 로딩이 끝날 때까지 멈춰 있다. 연출은 그 사이에 움직여야 한다.
        ProcessMode = ProcessModeEnum.Always;
        Sfx.Muted = CameraShake.Muted = true;
        // 오래 멈춘 프레임의 delta는 엔진이 잘라서 주므로 실제 시계로 잰다.
        _deadline = Time.GetTicksMsec() + (ulong)(LongestSeconds * 1000);
        for (uint type = 0; type < TypeLimit; type++)
            if (Units.SceneFor(type) != null) _types.Add(type);
        CameraNavigation.TryGroundPoint(Units.Camera, GetViewport().GetVisibleRect().GetCenter(), out _center);
    }

    public override void _ExitTree() => Sfx.Muted = CameraShake.Muted = false; // 로딩 중에 나갔을 때

    // 한 프레임에 한 종류씩 만들어 로딩 막대가 계속 움직이게 한다.
    public override void _Process(double delta)
    {
        if ((_keepIn -= delta) <= 0) KeepMaterials();
        if (Time.GetTicksMsec() < _deadline)
        {
            if (_next < _types.Count) { Show(_types[_next++]); return; }
            if (_next == _types.Count) { _next++; ShowEffects(); return; }
            _played += delta;
            if (_played < PlaySeconds) return;
        }
        KeepMaterials();
        Finished = true;
        SetProcess(false);
        Sfx.Muted = CameraShake.Muted = false;
        _shown.Clear();
        foreach (Node child in GetChildren()) child.QueueFree();
    }

    private void Show(uint type)
    {
        Unit fighter = Place(type);
        Strike(fighter);
        fighter.ApplyHealth(new HealthSnapshot(fighter.UnitId, 100, 100));
        fighter.ApplyHealth(new HealthSnapshot(fighter.UnitId, 60, 100));
        if (UnitCatalog.HasSiteMode(type))
        {
            Unit deployed = Place(type);
            deployed.ApplySiege(new SiegeSnapshot(deployed.UnitId, SiegeMode.Deployed, 0, 0));
            Strike(deployed);
            if (type == UnitCatalog.Ash) deployed.ApplyHealing(fighter.UnitId);
        }
        Kill(type, DeathCause.Shot);
        // 헤비가 아닌 유닛은 마지막 타격에 따라 다르게 죽는다. 파편은 같은 재질을 나눠 쓰니 한 종류로 충분하고, 타서 죽을 때
        // 몸에 씌우는 그을음만 메시 형식을 타므로 기어와 파일럿을 태운다(UnitDeathEffect가 동시에 받는 연출은 16개까지).
        if (type == UnitCatalog.GearMelee) { Kill(type, DeathCause.Blade); Kill(type, DeathCause.Blast); }
        if (type == UnitCatalog.GearMelee || UnitCatalog.IsPilot(type)) Kill(type, DeathCause.Fire);
    }

    // 유닛에 속하지 않는 서버 사건의 효과.
    private void ShowEffects()
    {
        SiegeRamImpact.Spawn(this, _center, 1);
        AddChild(new GearHealPulse { Position = _center });
        AddChild(new GearArcBolt { From = _center, To = _center + Vector3.Right * Spacing });
    }

    private void KeepMaterials()
    {
        _keepIn = KeepInterval;
        foreach (Node node in FindChildren("*", nameof(GeometryInstance3D), true, false))
        {
            var shape = (GeometryInstance3D)node;
            Keep(shape.MaterialOverride);
            Keep(shape.MaterialOverlay);
            Mesh mesh = node switch { MeshInstance3D instance => instance.Mesh, CpuParticles3D particles => particles.Mesh, _ => null };
            for (int surface = 0; surface < (mesh?.GetSurfaceCount() ?? 0); surface++)
            {
                Keep(mesh.SurfaceGetMaterial(surface));
                if (node is MeshInstance3D painted) Keep(painted.GetSurfaceOverrideMaterial(surface));
            }
        }
    }

    private void Keep(Material material)
    {
        if (material != null && _keptIds.Add(material.GetInstanceId())) _kept.Add(material);
    }

    private Unit Place(uint type)
    {
        var unit = Units.SceneFor(type).Instantiate<Unit>();
        unit.ResolveFocus = id => _shown.Find(other => other.UnitId == id);
        unit.Initialize((uint)_placed + 1, 0, 1);
        unit.SetLocalTeam(1);
        AddChild(unit);
        unit.ApplyServerPosition(_center.X + (_placed % Columns - (Columns - 1) / 2f) * Spacing,
            _center.Z + (_placed / Columns - 2) * Spacing);
        _placed++;
        _shown.Add(unit);
        return unit;
    }

    private static void Strike(Unit unit)
    {
        // 첫 상태의 공격은 지난 일로 보고 재생하지 않으므로 번호를 한 번 올린다. 표적은 맨 처음 세운 크루다.
        unit.ApplyServerState(new UnitState(UnitActivity.Idle, 0, 0, 0));
        unit.ApplyServerState(new UnitState(UnitActivity.Attack, 0, 1, 1));
    }

    private void Kill(uint type, DeathCause cause)
    {
        Unit unit = Place(type);
        unit.ApplyDeathCause(cause);
        unit.BeginDeath();
    }
}
