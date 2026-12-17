using Godot;
using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;

public partial class UnitManager : Node3D
{
    [Export] public Camera3D Camera;
    [Export] public PackedScene WorkerScene;
    [Export] public PackedScene KnightScene;
    [Export] public PackedScene ArcherScene;
    [Export] public PackedScene MedicScene;
    [Export] public PackedScene FlameAutomatonScene;
    [Export] public PackedScene SteamArtilleryScene;
    [Export] public PackedScene MinionKnightScene;
    [Export] public PackedScene MinionArcherScene;
    [Export] public PackedScene MinionHealerScene;
    [Export] public PackedScene MinionFurnaceScene;
    [Export] public PackedScene MinionWardenScene;
    [Export] public PackedScene MinionArcScene;
    [Export] public PackedScene HeroTestScene;
    [Export] public PackedScene HeroGolemScene;
    [Export] public PackedScene HeroMarshalScene;
    [Export] public PackedScene HeroRangerScene;
    [Export] public PackedScene SiegeRamScene;
    [Export] public PackedScene JungleBoarScene;
    [Export] public PackedScene JungleTreantScene;
    [Export] public ResourceManager Resources;
    [Export] public BuildingManager Buildings;
    public IReadOnlyCollection<uint> SelectedUnitIds => _selectedUnitIds;
    public IReadOnlyCollection<Unit> LiveUnits => _units.Values;
    public uint LocalTeam => _localTeam;
    public uint LocalPlayerId => _localPlayerId;
    public bool Spectating { get; private set; }
    public bool CommanderControl { get; set; }
    public uint DisplayTeam => Spectating ? 1u : _localTeam;
    // 체력바의 "내 것" 색. 관전자에게는 내 것이 없다.
    private uint DisplayPlayer => Spectating ? 0u : _localPlayerId;

    public void SetSpectator(bool enabled)
    {
        Spectating = enabled;
        if (enabled) ClearSelection();
        foreach (Unit unit in _units.Values) unit.SetLocalTeam(DisplayTeam, DisplayPlayer);
        if (GodotObject.IsInstanceValid(Buildings))
            foreach (Building building in Buildings.LiveBuildings) building.SetLocalTeam(DisplayTeam);
    }
    public Func<Vector3, bool> EffectVisibilityCheck { get; set; }
    // 소유하지 않은 유닛은 정보만 살펴보고 명령/부대 지정에는 넣지 않는다.
    public Unit InspectedUnit { get; private set; }
    public bool TryGetUnit(uint id, out Unit unit) => _units.TryGetValue(id, out unit);
    public PackedScene SceneFor(uint type) => type switch
    {
        UnitCatalog.Worker => WorkerScene,
        UnitCatalog.Knight => KnightScene,
        UnitCatalog.Archer => ArcherScene,
        UnitCatalog.FlameAutomaton => FlameAutomatonScene ??= GD.Load<PackedScene>("res://units/FlameAutomaton.tscn"),
        UnitCatalog.SteamArtillery => SteamArtilleryScene ??= GD.Load<PackedScene>("res://units/SteamArtillery.tscn"),
        UnitCatalog.Medic => MedicScene ??= GD.Load<PackedScene>("res://units/Medic.tscn"),
        UnitCatalog.MinionMelee => MinionKnightScene ??= GD.Load<PackedScene>("res://units/MinionKnight.tscn"),
        UnitCatalog.MinionRanged => MinionArcherScene ??= GD.Load<PackedScene>("res://units/MinionArcher.tscn"),
        UnitCatalog.MinionHealer => MinionHealerScene ??= GD.Load<PackedScene>("res://units/MinionHealer.tscn"),
        UnitCatalog.MinionFurnace => MinionFurnaceScene ??= GD.Load<PackedScene>("res://units/MinionFurnace.tscn"),
        UnitCatalog.MinionWarden => MinionWardenScene ??= GD.Load<PackedScene>("res://units/MinionWarden.tscn"),
        UnitCatalog.MinionArc => MinionArcScene ??= GD.Load<PackedScene>("res://units/MinionArc.tscn"),
        UnitCatalog.HeroTest => HeroTestScene ??= GD.Load<PackedScene>("res://units/HeroTest.tscn"),
        UnitCatalog.HeroGolem => HeroGolemScene ??= GD.Load<PackedScene>("res://units/HeroGolem.tscn"),
        UnitCatalog.HeroMarshal => HeroMarshalScene ??= GD.Load<PackedScene>("res://units/HeroMarshal.tscn"),
        UnitCatalog.HeroRanger => HeroRangerScene ??= GD.Load<PackedScene>("res://units/HeroRanger.tscn"),
        UnitCatalog.SiegeRam => SiegeRamScene ??= GD.Load<PackedScene>("res://units/SiegeRam.tscn"),
        UnitCatalog.JungleBoar => JungleBoarScene ??= GD.Load<PackedScene>("res://units/JungleBoar.tscn"),
        UnitCatalog.JungleTreant => JungleTreantScene ??= GD.Load<PackedScene>("res://units/JungleTreant.tscn"),
        _ => null
    };
    public event Action SelectionChanged;
    public event Action PositionsRendered;
    private readonly HashSet<uint> _selectedUnitIds = new();
    private readonly Dictionary<int, HashSet<uint>> _controlGroups = new();
    private const int MaxSelectedUnits = 64;
    private readonly Dictionary<uint, Unit> _units = new();
    private readonly HashSet<uint> _ramImpacts = new();
    private uint _localPlayerId;
    private uint _localTeam;
    private uint? _controlledHeroType;
    private readonly CommandTargetIndicator _targetIndicator = new();
    private readonly InterpolationClock _interpolation = new();

    public override void _Process(double delta)
    {
        if (_interpolation.HasTick)
        {
            _interpolation.Advance(delta);
            bool moved = false;
            foreach (Unit unit in _units.Values)
                moved |= unit.RenderPosition(_interpolation.RenderTick, delta);
            if (moved) PositionsRendered?.Invoke();
        }
        _targetIndicator.Refresh();
    }
    public override void _ExitTree() => _targetIndicator.Clear();

    public event Action<string> CommandRequested;

    public void Clear()
    {
        CommanderControl = false;
        _interpolation.Reset();
        _controlledHeroType = null;
        ClearSelectionCore();
        // 사망 연출 중인 유닛은 이미 사전에서 빠졌으므로 씬 자식도 함께 정리합니다.
        foreach (Node child in GetChildren())
        {
            if (child is not Unit && child is not MinionHealPulse && child is not SiegeRamImpact) continue;
            RemoveChild(child);
            child.QueueFree();
        }
        _units.Clear();
        _ramImpacts.Clear();
        _controlGroups.Clear();
        _localPlayerId = 0;
        _localTeam = 0;
        SelectionChanged?.Invoke();
    }

    public void SetLocalPlayer(uint playerId, uint team)
    {
        bool playerChanged = _localPlayerId != playerId || _localTeam != team;
        if (playerChanged) _controlGroups.Clear();
        _localPlayerId = playerId;
        _localTeam = team;
        if (playerChanged)
            foreach (Node child in GetChildren())
                if (child is Unit unit) unit.SetLocalTeam(DisplayTeam, DisplayPlayer);
        Buildings?.SetLocalTeam(team);
        _targetIndicator.Clear();
        bool selectionChanged = ValidateSelection(notify: false);
        if (playerChanged || selectionChanged) SelectionChanged?.Invoke();
    }

    // AOS는 선택 입력과 관계없이 서버가 지정한 내 영웅 한 기를 조종한다.
    public void SetHeroControl(uint? heroType)
    {
        if (_controlledHeroType == heroType)
        {
            if (heroType.HasValue) ValidateSelection();
            return;
        }
        _controlledHeroType = heroType;
        _controlGroups.Clear();
        ClearSelectionCore();
        if (heroType.HasValue) ValidateSelection(notify: false);
        SelectionChanged?.Invoke();
    }

    public void RequestTrainWorker() => RequestTrain(0);

    public string TownHallUpgradeBlockReason(Building hall)
    {
        if (!CommanderControl || Spectating || _controlledHeroType.HasValue || !CanUseSelectedBuilding(hall) ||
            hall.BuildingType != BuildingCatalog.TownHall) return Lang.T("아군 HQ를 선택하세요");
        if (hall.IsUnderConstruction) return Lang.T("HQ 건설 중");
        var tier = Buildings.TeamTier(hall.SideId);
        if (tier.Upgrading) return Lang.T("HQ 업그레이드 중");
        if (tier.TopTier) return Lang.T("최고 단계");
        if (hall.ProductionQueue.Count != 0) return Lang.T("노동자 생산 대기열을 비워주세요");
        if (!tier.HasUpgradeTerms) return Lang.T("업그레이드 정보 수신 대기");
        if (Buildings.CommanderWood < tier.NextWood) return Lang.T("나무 부족");
        return Buildings.CommanderOil < tier.NextOil ? Lang.T("기름 부족") : null;
    }

    public string ArmyUpgradeBlockReason(Building forge, bool attack)
    {
        if (!CommanderControl || Spectating || _controlledHeroType.HasValue || !CanUseSelectedBuilding(forge) ||
            forge.BuildingType != BuildingCatalog.Forge) return Lang.T("아군 조병창을 선택하세요");
        if (forge.IsUnderConstruction) return Lang.T("조병창 건설 중");
        var state = Buildings.ArmyUpgrade(forge.SideId);
        if (state.MaxLevel == 0) return Lang.T("연구 정보 수신 대기");
        if (state.Research(attack).Researching) return Lang.T("연구 중");
        if (state.Level(attack) >= state.MaxLevel) return Lang.T("최고 단계");
        if (Buildings.ForgeBusy(forge)) return Lang.T("이 조병창은 다른 연구 중");
        var next = state.Research(attack);
        return Buildings.CommanderWood < next.NextWood ? Lang.T("나무 부족") : Buildings.CommanderOil < next.NextOil ? Lang.T("기름 부족") : null;
    }

    public void RequestUpgradeArmy(bool attack, Building forge = null)
    {
        forge ??= Buildings?.SelectedBuilding;
        if (ArmyUpgradeBlockReason(forge, attack) == null)
            CommandRequested?.Invoke(Protocol.BuildUpgradeArmy(forge.BuildingId, attack));
    }

    public void RequestUpgradeTownHall(Building hall = null)
    {
        hall ??= Buildings?.SelectedBuilding;
        if (TownHallUpgradeBlockReason(hall) == null)
            CommandRequested?.Invoke(Protocol.BuildUpgradeTownHall(hall.BuildingId));
    }

    public void RequestHeroSkill(SkillDefinitionSnapshot definition, uint heroId, SkillInput input)
    {
        if (!_controlledHeroType.HasValue || definition.UnitType != _controlledHeroType || input.Slot != definition.Slot ||
            !TryGetUnit(heroId, out Unit hero) || !CanControl(hero) || hero.State.Activity is UnitActivity.Stun or UnitActivity.Dash) return;
        switch (definition.Target)
        {
            case SkillTargetMode.Self:
                CommandRequested?.Invoke(Protocol.BuildSelfSkill(input.Slot));
                break;
            case SkillTargetMode.Point when input.Point is Vector3 point && float.IsFinite(point.X) && float.IsFinite(point.Z):
                CommandRequested?.Invoke(Protocol.BuildPointSkill(input.Slot, point.X, point.Z));
                break;
            case SkillTargetMode.Enemy:
            case SkillTargetMode.Ally:
                if (input.Target is Unit { UnitType: UnitCatalog.Worker }) return;
                uint id, team;
                if (input.Target is Unit unit && CanInspect(unit)) { id = unit.UnitId; team = unit.Team; }
                else if (input.Target is Building building && GodotObject.IsInstanceValid(Buildings) && Buildings.CanInspect(building))
                { id = building.BuildingId; team = building.SideId; }
                else return;
                if ((team == _localTeam) != (definition.Target == SkillTargetMode.Ally)) return;
                CommandRequested?.Invoke(Protocol.BuildTargetSkill(input.Slot, id));
                break;
        }
    }

    // 생산 패널(F3)이 고른 건물은 선택하지 않아도 그 건물의 업그레이드·연구 조건과 요청을 씁니다(ForPanelBuilding).
    private bool CanUseSelectedBuilding(Building building) => _localPlayerId != 0 && _localTeam != 0 &&
        GodotObject.IsInstanceValid(Buildings) && GodotObject.IsInstanceValid(building) && Buildings.CanInspect(building) &&
        building.SideId == _localTeam &&
        (building == _panelBuilding || _selectedUnitIds.Count == 0 && InspectedUnit == null && building == Buildings.SelectedBuilding);

    private Building _panelBuilding;

    public T ForPanelBuilding<T>(Building building, Func<T> read)
    {
        Building old = _panelBuilding;
        _panelBuilding = building;
        try { return read(); }
        finally { _panelBuilding = old; }
    }

    // 생산 패널(F3): 이 타입의 우리 건물 중 지금 쓸 수 있는 첫 건물(ID 순, 완성된 것 먼저). 쓸 수 있는 게 없으면 첫 건물,
    // 하나도 없으면 null. reason은 그 건물로 했을 때 막히는 이유입니다.
    public Building PanelPick(uint buildingType, Func<Building, string> reason)
    {
        if (!GodotObject.IsInstanceValid(Buildings) || _localTeam == 0) return null;
        Building first = null;
        foreach (Building b in Buildings.LiveBuildings.Where(b => GodotObject.IsInstanceValid(b) && !b.IsQueuedForDeletion() &&
            b.SideId == _localTeam && b.BuildingType == buildingType).OrderBy(b => b.IsUnderConstruction).ThenBy(b => b.BuildingId))
        {
            first ??= b;
            if (ForPanelBuilding(b, () => reason(b)) == null) return b;
        }
        return first;
    }

    public bool CanCancelTraining(Building building, uint jobId) => jobId != 0 && CanUseSelectedBuilding(building) &&
        !building.IsUnderConstruction && building.ProductionJobs.Any(job => job.Id == jobId && job.OwnerId == _localPlayerId);

    public void RequestCancelTraining(Building building, uint jobId)
    {
        if (CanCancelTraining(building, jobId)) CommandRequested?.Invoke(Protocol.BuildCancelTrain(building.BuildingId, jobId));
    }

    public bool CanCancelConstruction(Building building) => CanUseSelectedBuilding(building) &&
        building.IsUnderConstruction && building.ConstructionOwnerId == _localPlayerId;

    public void RequestCancelConstruction(Building building)
    {
        if (CanCancelConstruction(building)) CommandRequested?.Invoke(Protocol.BuildCancelConstruction(building.BuildingId));
    }

    public void RequestTrain(uint unitType)
    {
        if (UnitCatalog.IsWorkshopUnit(unitType) && (!CommanderControl || Spectating)) return;
        if (_localPlayerId == 0 || _localTeam == 0 || _selectedUnitIds.Count > 0 || InspectedUnit != null ||
            !GodotObject.IsInstanceValid(Buildings)) return;

        Building producer = Buildings.SelectedBuilding;
        if (!GodotObject.IsInstanceValid(producer) || producer.IsQueuedForDeletion() || !producer.IsInsideTree() ||
            !producer.CanTrain(unitType) || producer.IsUnderConstruction || Buildings.IsTownHallUpgrading(producer) || producer.SideId != _localTeam ||
            Buildings.UnitRequirementBlockReason(unitType) != null || Buildings.TrainingTermsBlockReason(producer, unitType) != null ||
            producer.ProductionQueue.Count >= ProductionSnapshot.MaxQueue ||
            !Buildings.TryGetBuilding(producer.BuildingId, out Building registered) || registered != producer) return;

        // 생성 가능 여부와 비용은 서버에서 결정하고, UNIT 응답을 받은 뒤 표시합니다.
        CommandRequested?.Invoke(Protocol.BuildTrain(producer.BuildingId, unitType));
    }

    // 생산 패널: 이 유닛을 만들 수 있는 우리 완성 건물 중 대기열이 가장 짧은 곳(같으면 ID가 작은 곳). 선택과 무관합니다.
    public Building PanelProducer(uint unitType)
    {
        if (!GodotObject.IsInstanceValid(Buildings) || _localTeam == 0) return null;
        Building best = null;
        foreach (Building b in Buildings.LiveBuildings)
        {
            if (!GodotObject.IsInstanceValid(b) || b.IsQueuedForDeletion() || b.SideId != _localTeam || b.IsUnderConstruction ||
                !b.CanTrain(unitType) || Buildings.IsTownHallUpgrading(b)) continue;
            if (best == null || b.ProductionQueue.Count < best.ProductionQueue.Count ||
                b.ProductionQueue.Count == best.ProductionQueue.Count && b.BuildingId < best.BuildingId) best = b;
        }
        return best;
    }

    // 생산 패널의 이 유닛 대기 수(우리 건물 전체)
    public int PanelQueued(uint unitType) => !GodotObject.IsInstanceValid(Buildings) ? 0 :
        Buildings.LiveBuildings.Where(b => GodotObject.IsInstanceValid(b) && b.SideId == _localTeam)
            .Sum(b => b.ProductionQueue.Count(type => type == unitType));

    public string PanelTrainBlockReason(uint unitType, Building producer)
    {
        if (!CommanderControl || Spectating || _localPlayerId == 0) return Lang.T("지휘관만 생산할 수 있습니다");
        if (producer == null)
            return Lang.F("{0} 필요", BuildingCatalog.Name(unitType == UnitCatalog.Worker ? BuildingCatalog.TownHall :
                UnitCatalog.IsWorkshopUnit(unitType) ? BuildingCatalog.Workshop : BuildingCatalog.Barracks));
        if (producer.ProductionQueue.Count >= ProductionSnapshot.MaxQueue) return Lang.T("생산 대기열 가득 참");
        return Buildings.UnitRequirementBlockReason(unitType) ?? Buildings.TrainingTermsBlockReason(producer, unitType);
    }

    public bool RequestPanelTrain(uint unitType)
    {
        Building producer = PanelProducer(unitType);
        if (PanelTrainBlockReason(unitType, producer) != null) return false;
        CommandRequested?.Invoke(Protocol.BuildTrain(producer.BuildingId, unitType));
        return true;
    }

    // 생산 패널의 우클릭: 노동자 랠리(나무나 Ctrl)는 우리 HQ마다 RALLY, 아니면 병력 공용 랠리(ARMY_RALLY).
    public bool RequestProductionRally(Node3D target, Vector3 point, bool worker)
    {
        if (!CommanderControl || Spectating || _localTeam == 0 || !point.IsFinite() || !GodotObject.IsInstanceValid(Buildings)) return false;
        if (target != null && (!GodotObject.IsInstanceValid(target) || !target.IsInsideTree() || target.IsQueuedForDeletion())) return false;
        ResourceNode tree = target as ResourceNode;
        if (tree != null && (!GodotObject.IsInstanceValid(Resources) || tree.Amount <= 0 ||
            !Resources.TryGetResource(tree.ResourceId, out var registered) || registered != tree)) tree = null;
        if (!worker && tree == null)
        {
            // 아군 영웅을 찍으면 새 병력이 그 영웅의 호위대가 됩니다(ARMY_RALLY FOLLOW 영웅플레이어ID).
            if (AlliedHero(target) is Unit hero)
            {
                CommandRequested?.Invoke(Protocol.BuildArmyRallyFollow(hero.OwnerId));
                return true;
            }
            if (target != null) point = target.GlobalPosition;
            CommandRequested?.Invoke(Protocol.BuildArmyRally(point.X, point.Z));
            return true;
        }
        bool sent = false;
        foreach (Building hall in Buildings.LiveBuildings.Where(b => GodotObject.IsInstanceValid(b) && b.SideId == _localTeam &&
            b.BuildingType == BuildingCatalog.TownHall).OrderBy(b => b.BuildingId))
        {
            CommandRequested?.Invoke(tree != null ? Protocol.BuildRallyGather(hall.BuildingId, tree.ResourceId) :
                Protocol.BuildRallyMove(hall.BuildingId, point.X, point.Z));
            sent = true;
        }
        return sent;
    }

    public bool TryGetSelectedWorker(out Unit worker)
    {
        worker = null;
        foreach (uint id in _selectedUnitIds)
            if (_units.TryGetValue(id, out Unit candidate) && candidate.UnitType == 0 && CanControl(candidate) &&
                (worker == null || id < worker.UnitId)) worker = candidate;
        return worker != null;
    }

    // 노동자ID 0이면 작업판에 맡깁니다(지휘관만). 아니면 선택한 내 노동자가 맡습니다.
    public bool RequestBuild(uint type, Vector3 position, uint workerId)
    {
        if (!BuildingCatalog.IsPlayerBuildable(type) || !position.IsFinite() || !BoardWorker(workerId) ||
            !GodotObject.IsInstanceValid(Buildings) || Buildings.BuildingRequirementBlockReason(type) != null) return false;
        CommandRequested?.Invoke(Protocol.BuildConstruction(type, position.X, position.Z, workerId));
        return true;
    }

    // 작업판 명령을 보낼 수 있는지: 0은 작업판(지휘관), 아니면 선택한 내 노동자.
    private bool BoardWorker(uint workerId) => workerId == 0 ? CommanderControl :
        _selectedUnitIds.Contains(workerId) && _units.TryGetValue(workerId, out Unit worker) && worker.UnitType == 0 && CanControl(worker);

    // JOB_CANCEL: 작업판의 우리 작업을 취소합니다. 시작 전이면 서버가 비용을 모두 돌려줍니다.
    public bool RequestCancelJob(uint jobId)
    {
        if (!CommanderControl || jobId == 0) return false;
        CommandRequested?.Invoke(Protocol.BuildCancelJob(jobId));
        return true;
    }

    // GATHER_IDLE: 쉬는 노동자 전부를 채집 구역으로 보냅니다.
    public bool RequestWorkerTarget(int target)
    {
        if (!CommanderControl || target < 0) return false;
        CommandRequested?.Invoke(Protocol.BuildWorkerTarget(target));
        return true;
    }

    public bool RequestGatherIdle()
    {
        if (!CommanderControl) return false;
        CommandRequested?.Invoke(Protocol.GatherIdle);
        return true;
    }

    // 길 조각마다 작업판 작업이 생깁니다. 노동자를 골랐으면 그 노동자가 첫 조각을 맡습니다. 자리·비용은 서버가 다시 검사합니다.
    // LOG_ZONE·STORE_ZONE: 지휘관이 우리 팀 채집·저장 구역에 칸 사각형을 더하거나 뺍니다. 두 모서리 칸을 포함합니다.
    public bool RequestZone(ZoneKind kind, bool add, Vector2I from, Vector2I to)
    {
        if (!CommanderControl || kind == ZoneKind.None) return false;
        CommandRequested?.Invoke(Protocol.BuildZone(kind, add, from, to));
        return true;
    }

    // 선택한 아군 땅굴이 완성됐고 아직 출구가 없을 때만 출구를 냅니다. 자리·시야는 서버가 다시 검사합니다.
    public bool CanOpenTunnelExit(Building tunnel) => CommanderControl && !Spectating && CanUseSelectedBuilding(tunnel) &&
        tunnel.BuildingType == BuildingCatalog.Tunnel && !tunnel.IsUnderConstruction && Buildings.TunnelPartner(tunnel) == null;

    // PUMP_WORKERS: 선택한 우리 시추탑·석탄 시추기의 일할 노동자 수. 서버가 보낸 최대 안에서만 보냅니다.
    public bool CanSetPumpStaff(Building pump, int count) => CommanderControl && !Spectating && CanUseSelectedBuilding(pump) &&
        PumpStaffInRange(pump, count);

    // 건물 위 [-] [N] [+](PumpStaffBadges): 선택하지 않은 우리 편 완성 펌프에도 정할 수 있습니다.
    public bool CanSetPumpStaffOnMap(Building pump, int count) => CommanderControl && !Spectating && !_controlledHeroType.HasValue &&
        _localTeam != 0 && GodotObject.IsInstanceValid(pump) && pump.SideId == _localTeam && !pump.IsUnderConstruction &&
        PumpStaffInRange(pump, count);

    private static bool PumpStaffInRange(Building pump, int count) =>
        BuildingManager.IsPump(pump.BuildingType) && pump.Staff is PumpStaff staff && count >= 0 && count <= staff.Max && count != staff.Wanted;

    public bool RequestPumpStaff(Building pump, int count, bool onMap = false)
    {
        if (!(onMap ? CanSetPumpStaffOnMap(pump, count) : CanSetPumpStaff(pump, count))) return false;
        CommandRequested?.Invoke(Protocol.BuildPumpWorkers(pump.BuildingId, count));
        return true;
    }

    public bool RequestTunnelExit(Building tunnel, Vector3 position)
    {
        if (!position.IsFinite() || !CanOpenTunnelExit(tunnel)) return false;
        CommandRequested?.Invoke(Protocol.BuildTunnelExit(tunnel.BuildingId, position.X, position.Z));
        return true;
    }

    public bool RequestConstruct(Building building, uint workerId)
    {
        if (!GodotObject.IsInstanceValid(building) || building.IsQueuedForDeletion() || !building.IsInsideTree() ||
            !building.IsUnderConstruction || building.SideId != _localTeam ||
            !GodotObject.IsInstanceValid(Buildings) || !Buildings.TryGetBuilding(building.BuildingId, out Building registered) ||
            registered != building || !_selectedUnitIds.Contains(workerId) ||
            !_units.TryGetValue(workerId, out Unit worker) || worker.UnitType != 0 || !CanControl(worker)) return false;
        // 접근 중인 일꾼도 서버에서 예약되므로 사용 중 여부는 서버 응답으로만 판단합니다.
        _targetIndicator.Clear();
        CommandRequested?.Invoke(Protocol.BuildConstruct(building.BuildingId, workerId));
        return true;
    }

    public void RequestMove(Vector3 point)
    {
        ValidateSelection();
        if (_selectedUnitIds.Count == 0)
        {
            GD.Print("내 유닛을 좌클릭으로 먼저 선택하세요.");
            return;
        }
        string command = Protocol.BuildMove(
            _selectedUnitIds,
            point.X,
            point.Z
        );
        _targetIndicator.Clear();
        _targetIndicator.ShowGround(this, point, attack: false);
        CommandRequested?.Invoke(command);
    }

    public void RequestStop() => RequestStationaryOrder(false);
    public void RequestHold() => RequestStationaryOrder(true);

    private void RequestStationaryOrder(bool hold)
    {
        ValidateSelection();
        if (_selectedUnitIds.Count == 0) return;
        _targetIndicator.Clear();
        // 각 유닛의 현재 위치와 작업 취소는 서버에서 결정합니다.
        CommandRequested?.Invoke(hold ? Protocol.BuildHold(_selectedUnitIds) : Protocol.BuildStop(_selectedUnitIds));
    }

    private bool IsEnemy(Node3D target)
    {
        if (_localPlayerId == 0 || _localTeam == 0 || !GodotObject.IsInstanceValid(target) ||
            target.IsQueuedForDeletion() || !target.IsInsideTree()) return false;
        return target switch
        {
            Unit unit => !unit.IsDying && unit.Team != _localTeam &&
                _units.TryGetValue(unit.UnitId, out Unit registered) && registered == unit,
            Building building => building.SideId != _localTeam && GodotObject.IsInstanceValid(Buildings) &&
                Buildings.CanInspect(building) &&
                Buildings.TryGetBuilding(building.BuildingId, out Building registered) && registered == building,
            _ => false
        };
    }

    public void RequestAttackMove(Vector3 point)
    {
        ValidateSelection();
        if (_selectedUnitIds.Count == 0 || !float.IsFinite(point.X) || !float.IsFinite(point.Z))
            return;

        // 이동 중 적 탐색과 공격 전환은 서버에서 결정합니다.
        _targetIndicator.Clear();
        _targetIndicator.ShowGround(this, point, attack: true);
        CommandRequested?.Invoke(Protocol.BuildAttackMove(_selectedUnitIds, point.X, point.Z));
    }

    // 다른 플레이어가 조종하는 살아 있는 아군 영웅. 호위대(FOLLOW·ARMY_RALLY FOLLOW)의 대상입니다.
    public Unit AlliedHero(Node3D target) =>
        target is Unit unit && GodotObject.IsInstanceValid(unit) && !unit.IsQueuedForDeletion() && !unit.IsDying &&
        UnitCatalog.IsHero(unit.UnitType) && _localTeam != 0 && unit.Team == _localTeam && unit.OwnerId != _localPlayerId &&
        _units.TryGetValue(unit.UnitId, out Unit registered) && registered == unit ? unit : null;

    // 그 플레이어의 살아 있는 영웅 유닛(호위 랠리 선). 죽어 있거나 보이지 않으면 null
    public Unit LiveHeroOf(uint ownerId) => ownerId == 0 ? null : _units.Values.FirstOrDefault(u =>
        GodotObject.IsInstanceValid(u) && !u.IsQueuedForDeletion() && !u.IsDying && u.OwnerId == ownerId && UnitCatalog.IsHero(u.UnitType));

    // 지휘관이 병력을 골라 아군 영웅을 우클릭하면 그 영웅의 호위대로 붙입니다. 함께 고른 노동자는 지금처럼 그 자리로 갑니다.
    // 병력이 없거나 영웅 유저면 false를 돌려 보통 이동으로 처리합니다. 대상·소유권은 서버가 다시 검사합니다.
    public bool RequestFollow(Unit target, Vector3 point)
    {
        if (_controlledHeroType.HasValue || Spectating || AlliedHero(target) is not Unit hero) return false;
        ValidateSelection();
        var army = new List<uint>();
        var others = new List<uint>();
        foreach (uint id in _selectedUnitIds.OrderBy(id => id))
        {
            if (!_units.TryGetValue(id, out Unit unit) || !CanControl(unit)) continue;
            if (UnitCatalog.IsBarracksUnit(unit.UnitType) || UnitCatalog.IsWorkshopUnit(unit.UnitType)) army.Add(id);
            else others.Add(id);
        }
        if (army.Count == 0) return false;
        _targetIndicator.Clear();
        CommandRequested?.Invoke(Protocol.BuildFollow(hero.UnitId, army));
        if (others.Count > 0) CommandRequested?.Invoke(Protocol.BuildMove(others, point.X, point.Z));
        return true;
    }

    // 모든 일반 우클릭의 진입점. 새 대상의 기본 행동은 이곳에 추가합니다.
    public void RequestContextOrder(Node3D target, Vector3 point)
    {
        if (target is ItemCrateView crate)
        {
            if (!GodotObject.IsInstanceValid(crate) || crate.IsQueuedForDeletion() || !crate.IsVisibleInTree() ||
                !crate.Available || crate.LocalTeam != _localTeam) return;
            ValidateSelection();
            if (_controlledHeroType.HasValue && crate.Snapshot.PlayerId == _localPlayerId)
            {
                Unit hero = _units.Values.FirstOrDefault(u => CanControl(u) && UnitCatalog.IsHero(u.UnitType) &&
                    (u.HealthBar.MaxHP == 0 || u.HealthBar.CurrentHP > 0));
                if (hero != null) CommandRequested?.Invoke(Protocol.BuildPickupCrate(hero.UnitId, crate.Snapshot.Id));
            }
            else if (!_controlledHeroType.HasValue && TryGetSelectedWorker(out Unit worker))
                CommandRequested?.Invoke(Protocol.BuildDeliverItem(crate.Snapshot.Id, worker.UnitId));
            return;
        }
        // 에테르 분출구·떨어진 가스통은 지휘관 크루가 채운다. 파일럿이나 크루 없는 선택은 그 자리로 간다.
        if (target is EtherSourceView ether)
        {
            if (!GodotObject.IsInstanceValid(ether) || ether.IsQueuedForDeletion() || !ether.IsVisibleInTree() || !ether.Available) return;
            ValidateSelection();
            uint[] crews = _controlledHeroType.HasValue ? Array.Empty<uint>() : SelectedWorkers(carryingOnly: false);
            if (crews.Length == 0) { if (_selectedUnitIds.Count > 0) RequestMove(point); return; }
            _targetIndicator.Show(ether);
            CommandRequested?.Invoke(Protocol.BuildGather(ether.Snapshot.Id, crews));
            uint[] others = _selectedUnitIds.Where(id => Array.IndexOf(crews, id) < 0).ToArray();
            if (others.Length > 0) CommandRequested?.Invoke(Protocol.BuildMove(others, point.X, point.Z));
            return;
        }
        // 중앙 마석은 영웅의 전용 상호작용이다. RTS 선택/집결 명령으로 흘려보내지 않는다.
        if (target is GoldNuggetView nugget)
        {
            if (!_controlledHeroType.HasValue || !GodotObject.IsInstanceValid(nugget) ||
                nugget.IsQueuedForDeletion() || !nugget.IsVisibleInTree() || !nugget.Available) return;
            ValidateSelection();
            Unit collector = _units.Values.FirstOrDefault(unit => CanControl(unit) && UnitCatalog.IsHero(unit.UnitType) &&
                (unit.HealthBar.MaxHP == 0 || unit.HealthBar.CurrentHP > 0));
            if (collector == null) return;
            _targetIndicator.Clear();
            CommandRequested?.Invoke(Protocol.BuildCollectGold(collector.UnitId, nugget.Snapshot.Id));
            return;
        }
        if (target is TributeEventView tribute)
        {
            if (!_controlledHeroType.HasValue || !GodotObject.IsInstanceValid(tribute) ||
                tribute.IsQueuedForDeletion() || !tribute.IsVisibleInTree() || !tribute.Active || tribute.EventId == 0) return;
            ValidateSelection();
            Unit hero = _units.Values.FirstOrDefault(unit => CanControl(unit) && UnitCatalog.IsHero(unit.UnitType) &&
                (unit.HealthBar.MaxHP == 0 || unit.HealthBar.CurrentHP > 0));
            if (hero == null) return;
            _targetIndicator.Clear();
            CommandRequested?.Invoke(Protocol.BuildTribute(hero.UnitId, tribute.EventId));
            return;
        }
        if (_controlledHeroType.HasValue)
        {
            ValidateSelection();
            if (_selectedUnitIds.Count == 0) return;
        }
        if (GodotObject.IsInstanceValid(Buildings) && Buildings.SelectedBuilding is Building producer && _selectedUnitIds.Count == 0)
        {
            RequestRally(producer, target, point);
            return;
        }
        switch (target)
        {
            case Unit unit:
                if (!GodotObject.IsInstanceValid(unit) || unit.IsQueuedForDeletion() ||
                    !_units.TryGetValue(unit.UnitId, out Unit registered) || registered != unit)
                    return;
                if (IsEnemy(unit)) RequestAttack(unit);
                else if (!RequestFollow(unit, point)) RequestMove(point);
                break;
            case ResourceNode resource:
                if (_controlledHeroType.HasValue) RequestMove(point);
                else RequestGather(resource);
                break;
            case Building building:
                if (!GodotObject.IsInstanceValid(building) || building.IsQueuedForDeletion() ||
                    !GodotObject.IsInstanceValid(Buildings) ||
                    !Buildings.TryGetBuilding(building.BuildingId, out Building registeredBuilding) || registeredBuilding != building)
                    return;
                if (IsEnemy(building)) RequestAttack(building);
                else if (building.IsUnderConstruction && TryGetSelectedWorker(out Unit builder)) RequestConstruct(building, builder.UnitId);
                else if (!RequestTunnel(building) && !RequestGatherAt(building) && !RequestReturnResources(building)) RequestMove(point);
                break;
            case null:
                if (EnemyPileAt?.Invoke(point) is uint pile && pile != 0 && RequestAttackPile(pile)) break;
                RequestMove(point);
                break;
        }
    }

    // 땅을 오른쪽 클릭한 자리에 보이는 적 자원 더미가 있으면 그 ID (MapWorld.EnemyPileAt). 0이면 없음
    public Func<Vector3, uint> EnemyPileAt;

    // 고른 유닛으로 적 자원 더미를 칩니다.
    public bool RequestAttackPile(uint pileId)
    {
        ValidateSelection();
        if (_selectedUnitIds.Count == 0 || pileId == 0) return false;
        CommandRequested?.Invoke(Protocol.BuildAttack(pileId, _selectedUnitIds));
        return true;
    }

    private void RequestRally(Building producer, Node3D target, Vector3 point)
    {
        if (!CanUseSelectedBuilding(producer) || !producer.IsProducer || !point.IsFinite()) return;
        if (target != null && (!GodotObject.IsInstanceValid(target) || !target.IsInsideTree() || target.IsQueuedForDeletion())) return;
        if (target == producer)
        {
            CommandRequested?.Invoke(Protocol.BuildRallyClear(producer.BuildingId));
            return;
        }
        if (target is ResourceNode resource)
        {
            if (!GodotObject.IsInstanceValid(Resources) || resource.Amount <= 0 ||
                !Resources.TryGetResource(resource.ResourceId, out var registered) || registered != resource) return;
            if (producer.BuildingType == BuildingCatalog.TownHall)
            {
                CommandRequested?.Invoke(Protocol.BuildRallyGather(producer.BuildingId, resource.ResourceId));
                return;
            }
            point = resource.GlobalPosition;
        }
        // 위치 표시는 RALLY 응답이 온 뒤에만 변경한다. 이동/채집 결정도 서버에서 처리한다.
        CommandRequested?.Invoke(Protocol.BuildRallyMove(producer.BuildingId, point.X, point.Z));
    }

    public void RequestGather(ResourceNode target)
    {
        ValidateSelection();
        if (_selectedUnitIds.Count == 0 || !GodotObject.IsInstanceValid(target) ||
            target.IsQueuedForDeletion() || !target.IsInsideTree() || target.ResourceId == 0 || target.Amount <= 0)
            return;

        // 혼합 선택도 그대로 전달합니다. 서버가 소유권과 채집 능력을 최종 검사합니다.
        _targetIndicator.Show(target);
        CommandRequested?.Invoke(Protocol.BuildGather(target.ResourceId, _selectedUnitIds));
    }

    // 완성된 아군 시추탑(기름)이나 석탄 시추기(목재)에서 캡니다.
    public bool RequestGatherAt(Building target)
    {
        if (!CanUseResourceBuilding(target) || target.BuildingType is not (BuildingCatalog.OilDerrick or BuildingCatalog.CoalDrill)) return false;
        uint[] workers = SelectedWorkers(carryingOnly: false);
        if (workers.Length == 0) return false;
        _targetIndicator.Show(target);
        CommandRequested?.Invoke(Protocol.BuildGather(target.BuildingId, workers));
        return true;
    }

    // 짝 땅굴이 완성된 아군 땅굴: 선택한 내 유닛(지휘관 병력 또는 내 영웅)이 들어가 짝 옆으로 나옵니다.
    // 짝이 없거나 아직 공사 중이면 일반 이동으로 다가갑니다. 이동 가능 여부는 서버가 다시 검사합니다.
    public bool RequestTunnel(Building target)
    {
        ValidateSelection();
        if (Spectating || _localTeam == 0 || !GodotObject.IsInstanceValid(Buildings) ||
            target.BuildingType != BuildingCatalog.Tunnel || Buildings.TunnelExit(target) == null) return false;
        uint[] units = _selectedUnitIds.Where(id => _units.TryGetValue(id, out Unit unit) && CanControl(unit))
            .OrderBy(id => id).ToArray();
        if (units.Length == 0) return false;
        _targetIndicator.Show(target);
        CommandRequested?.Invoke(Protocol.BuildTunnel(target.BuildingId, units));
        return true;
    }

    public bool RequestReturnResources(Building target)
    {
        // Only the HQ takes cargo by hand; storage zones take the rest (the branch was removed 2026-12-10).
        if (!CanUseResourceBuilding(target) || target.BuildingType != BuildingCatalog.TownHall)
            return false;
        uint[] workers = SelectedWorkers(carryingOnly: true);
        if (workers.Length == 0) return false;
        _targetIndicator.Show(target);
        CommandRequested?.Invoke(Protocol.BuildReturn(target.BuildingId, workers));
        return true;
    }

    private bool CanUseResourceBuilding(Building building) => !_controlledHeroType.HasValue && !Spectating &&
        _localTeam != 0 && GodotObject.IsInstanceValid(building) && building.IsInsideTree() &&
        !building.IsQueuedForDeletion() && !building.IsUnderConstruction && building.SideId == _localTeam &&
        GodotObject.IsInstanceValid(Buildings) && Buildings.CanInspect(building) &&
        Buildings.TryGetBuilding(building.BuildingId, out Building registered) && registered == building;

    private uint[] SelectedWorkers(bool carryingOnly)
    {
        ValidateSelection();
        return _selectedUnitIds.Where(id => _units.TryGetValue(id, out Unit unit) &&
            unit.UnitType == UnitCatalog.Worker && CanControl(unit) && (!carryingOnly || unit.State.Carrying > 0))
            .OrderBy(id => id).ToArray();
    }

    public void RequestAttack(Node3D target)
    {
        ValidateSelection();
        if (_selectedUnitIds.Count == 0 || !IsEnemy(target))
            return;

        uint id = target is Unit unit ? unit.UnitId : ((Building)target).BuildingId;
        string command = Protocol.BuildAttack(id, _selectedUnitIds);
        _targetIndicator.Show(target);
        CommandRequested?.Invoke(command);
    }

    public void HandleHealth(HealthSnapshot health)
    {
        if (_units.TryGetValue(health.Id, out Unit unit)) unit.ApplyHealth(health);
    }

    public void HandleShield(ShieldSnapshot shield)
    {
        if (_units.TryGetValue(shield.Id, out Unit unit) && !unit.IsDying) unit.HealthBar.ApplyShield(shield.Amount);
    }

    public void HandleDeath(DeathSnapshot death)
    {
        if (_units.TryGetValue(death.UnitId, out Unit unit)) unit.ApplyDeathCause(death.Cause);
    }

    public void HandleRamImpact(RamImpactSnapshot impact)
    {
        if (!_units.TryGetValue(impact.UnitId, out Unit ram) || ram.UnitType != UnitCatalog.SiegeRam ||
            ram.Team != impact.Team || ram.IsDying || !_ramImpacts.Add(impact.UnitId)) return;
        SiegeRamImpact.Spawn(this, impact.Position, impact.Team);
        Sfx.At("ram-impact", impact.Position);
    }

    // Only explicit server healing events create effects. Neither changes local HP.
    public void HandleMinionHeal(string[] parts)
    {
        if (parts.Length != 5 || parts[0] != "MINION_HEAL" ||
            !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint id) || id == 0 ||
            !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
            !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) ||
            !float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float radius) ||
            !float.IsFinite(x) || !float.IsFinite(z) || !float.IsFinite(radius) || radius <= 0 ||
            !_units.TryGetValue(id, out Unit source) ||
            source.UnitType != UnitCatalog.MinionHealer ||
            !CanInspect(source) || HasNode($"MinionHeal_{id}")) return;

        var pulse = new MinionHealPulse {
            Name = $"MinionHeal_{id}", Radius = radius,
            VisibilityCheck = EffectVisibilityCheck
        };
        AddChild(pulse);
        pulse.GlobalPosition = new Vector3(x, .08f, z);
    }

    // MINION_ARC sourceId fromX fromZ toX toZ: one bounce of an arc minion's attack, sent to
    // teams that know the enemy it jumped to. The source may be out of sight.
    public void HandleMinionArc(string[] parts)
    {
        if (parts.Length != 6 || parts[0] != "MINION_ARC" ||
            !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint id) || id == 0 ||
            !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float fromX) || !float.IsFinite(fromX) ||
            !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float fromZ) || !float.IsFinite(fromZ) ||
            !float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float toX) || !float.IsFinite(toX) ||
            !float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float toZ) || !float.IsFinite(toZ)) return;
        Vector3 from = new(fromX, 0, fromZ), to = new(toX, 0, toZ);
        // The chain starts when the arrow lands (ArrowFlight takes distance / 32 seconds).
        float delay = _units.TryGetValue(id, out Unit source) ? Mathf.Clamp(source.GlobalPosition.DistanceTo(from) / 32, .10f, .30f) : 0;
        AddChild(new MinionArcBolt { Name = $"MinionArc_{id}_{GetChildCount()}", From = from, To = to, Delay = delay,
            VisibilityCheck = EffectVisibilityCheck });
    }

    public void HandlePosition(string[] parts)
    {
        if (parts.Length != 4)
            return;

        if (!uint.TryParse(parts[1], out uint unitId))
            return;

        if (!float.TryParse(
                parts[2], NumberStyles.Float,
                CultureInfo.InvariantCulture, out float x))
            return;

        if (!float.TryParse(
                parts[3], NumberStyles.Float,
                CultureInfo.InvariantCulture, out float z))
            return;

        if (!float.IsFinite(x) || !float.IsFinite(z))
            return;

        if (_units.TryGetValue(unitId, out Unit unit))
        {
            if (_interpolation.HasTick) unit.BufferServerPosition(x, z);
            else unit.ApplyServerPosition(x, z); // 첫 TICK 전의 초기 스냅샷/미리보기
        }
    }

    public void HandleTick(string[] parts)
    {
        if (parts.Length != 2 || !uint.TryParse(parts[1], NumberStyles.None,
                CultureInfo.InvariantCulture, out uint tick)) return;
        bool hadTick = _interpolation.HasTick;
        long completedTick = _interpolation.CurrentTick;
        if (!_interpolation.BeginTick(tick)) return;
        // 다음 TICK도 앞 틱의 완료를 보장합니다. 큐가 잠깐 빈 것은 경계가 아닙니다.
        foreach (Unit unit in _units.Values)
            unit.CapturePosition(hadTick ? completedTick : _interpolation.CurrentTick - 1);
    }

    public void HandleTickEnd(string[] parts)
    {
        if (parts.Length != 2 || !uint.TryParse(parts[1], NumberStyles.None,
                CultureInfo.InvariantCulture, out uint tick) || !_interpolation.CompleteTick(tick)) return;
        foreach (Unit unit in _units.Values)
            unit.CapturePosition(_interpolation.CurrentTick);
    }

    public void HandleSpawn(string[] parts)
    {
        // UNIT type id owner x z team. 하수인·이벤트 유닛은 owner 0으로 자동 행동한다.
        if (parts.Length != 7)
            return;

        if (!uint.TryParse(parts[1], out uint unitType))
            return;

        if (!uint.TryParse(parts[2], out uint unitId) || unitId == 0)
            return;

        if (!uint.TryParse(parts[3], out uint ownerID))
            return;

        if ((ownerID == 0) != UnitCatalog.IsAutonomous(unitType)) return;

        // Team 0 is only for neutral jungle monsters.
        if (!uint.TryParse(parts[6], out uint team) || (team == 0) != UnitCatalog.IsNeutral(unitType))
            return;

        if (!float.TryParse(
                parts[4], NumberStyles.Float,
                CultureInfo.InvariantCulture, out float x))
            return;

        if (!float.TryParse(
                parts[5], NumberStyles.Float,
                CultureInfo.InvariantCulture, out float z))
            return;

        if (!float.IsFinite(x) || !float.IsFinite(z))
            return;

        PackedScene scene = SceneFor(unitType);

        if (scene == null)
        {
            GD.PushWarning($"유닛 리소스를 확인하세요. 타입: {unitType}");
            return;
        }

        // 이미 등록된 유닛이면 중복 생성하지 않고 정보 갱신
        if (_units.TryGetValue(unitId, out Unit existing))
        {
            if (existing.UnitType != unitType)
            {
                GD.PushWarning($"이미 등록된 유닛의 타입이 다릅니다. ID: {unitId}");
                return;
            }
            existing.Initialize(unitId, ownerID, team);
            if (!CanControl(existing)) ForgetGroupUnit(unitId);
            if (_targetIndicator.Target == existing && !IsEnemy(existing)) _targetIndicator.Clear();
            existing.ApplyServerPosition(x, z);
            if (_interpolation.HasTick) existing.CapturePosition(_interpolation.CurrentTick);
            ValidateSelection();
            if (InspectedUnit == existing) SelectionChanged?.Invoke();
            return;
        }

        Unit unit = scene.Instantiate<Unit>();

        unit.ResolveFocus = ResolveFocus;

        unit.Initialize(unitId, ownerID, team);
        unit.SetLocalTeam(DisplayTeam, DisplayPlayer);
        unit.Name = $"Unit_{unitId}";

        AddChild(unit);

        unit.ApplyServerPosition(x, z);
        if (_interpolation.HasTick) unit.CapturePosition(_interpolation.CurrentTick);

        _units.Add(unitId, unit);
        if (_controlledHeroType.HasValue) ValidateSelection();
    }

    public Node3D ResolveFocus(uint id)
    {
        if (_units.TryGetValue(id, out Unit unit)) return unit;
        if (GodotObject.IsInstanceValid(Buildings) && Buildings.TryGetBuilding(id, out Building building))
            return building;
        if (GodotObject.IsInstanceValid(Resources) && Resources.TryGetResource(id, out ResourceNode resource))
            return resource;
        return null;
    }

    // STATE id activity carrying focusId swingSequence [carryType]
    public void HandleState(StateSnapshot snapshot)
    {
        if (!_units.TryGetValue(snapshot.Id, out Unit unit)) return;
        unit.ApplyServerState(snapshot.State);
        if (snapshot.State.Activity != UnitActivity.Inside) return;
        // Like gas in StarCraft, a worker going into a derrick drops out of the selection.
        unit.SetSelected(false);
        bool selectionChanged = _selectedUnitIds.Remove(snapshot.Id);
        if (InspectedUnit == unit) { InspectedUnit = null; selectionChanged = true; }
        if (_targetIndicator.Target == unit || _selectedUnitIds.Count == 0) _targetIndicator.Clear();
        if (selectionChanged) SelectionChanged?.Invoke();
    }

    public void HandleRemove(string[] parts)
    {
        if (parts.Length != 2 || !uint.TryParse(parts[1], out uint unitId))
            return;

        if (!_units.Remove(unitId, out Unit unit))
            return;

        unit.SetSelected(false);
        bool selectionChanged = _selectedUnitIds.Remove(unitId);
        if (InspectedUnit == unit) { InspectedUnit = null; selectionChanged = true; }
        ForgetGroupUnit(unitId);
        if (_targetIndicator.Target == unit || _selectedUnitIds.Count == 0) _targetIndicator.Clear();
        unit.Name = $"Dying_{unitId}";
        // A ram that hit its target was already heard in its impact.
        if (unit.IsVisibleInTree() && !_ramImpacts.Contains(unitId) && SoundBank.Death(unit.UnitType) is string death)
            Sfx.At(death, unit.GlobalPosition);
        unit.BeginDeath();
        if (_controlledHeroType.HasValue) selectionChanged |= ValidateSelection(notify: false);
        if (selectionChanged) SelectionChanged?.Invoke();
    }

    // HIDE는 사망이 아닙니다. 대상 조회·입력에서 즉시 빼고, 재등장 시 새 스냅샷을 받습니다.
    public void HandleHide(string[] parts)
    {
        if (parts.Length != 2 || !uint.TryParse(parts[1], out uint id)) return;
        if (GetNodeOrNull<MinionHealPulse>($"MinionHeal_{id}") is MinionHealPulse pulse)
        {
            RemoveChild(pulse);
            pulse.QueueFree();
        }
        if (!_units.Remove(id, out Unit unit)) return;
        unit.SetSelected(false);
        bool selectionChanged = _selectedUnitIds.Remove(id);
        if (InspectedUnit == unit) { InspectedUnit = null; selectionChanged = true; }
        ForgetGroupUnit(id);
        if (_targetIndicator.Target == unit || _selectedUnitIds.Count == 0) _targetIndicator.Clear();
        unit.Hide();
        RemoveChild(unit);
        unit.QueueFree();
        if (_controlledHeroType.HasValue) selectionChanged |= ValidateSelection(notify: false);
        if (selectionChanged) SelectionChanged?.Invoke();
    }

    public void SelectSingle(Unit unit)
    {
        if (_controlledHeroType.HasValue) { ValidateSelection(); return; }
        if (!CanInspect(unit))
        {
            ClearSelection();
            return;
        }

        bool controllable = CanControl(unit);
        bool selectionChanged = controllable ? _selectedUnitIds.Count != 1 || !_selectedUnitIds.Contains(unit.UnitId)
            : InspectedUnit != unit || _selectedUnitIds.Count > 0;
        ClearSelectionCore();
        if (controllable) SelectUnit(unit);
        else { InspectedUnit = unit; unit.SetSelected(true); }
        if (selectionChanged) SelectionChanged?.Invoke();
    }

    private void SelectUnit(Unit unit)
    {
        if (_selectedUnitIds.Count < MaxSelectedUnits && _selectedUnitIds.Add(unit.UnitId))
            unit.SetSelected(true);
    }

    public bool CanControl(Unit unit) => GodotObject.IsInstanceValid(unit) && unit.IsInsideTree() &&
        !Spectating && !unit.IsQueuedForDeletion() && !unit.IsDying && _localPlayerId != 0 && unit.OwnerId == _localPlayerId &&
        (!_controlledHeroType.HasValue || unit.UnitType == _controlledHeroType.Value && unit.Team == _localTeam) &&
        _units.TryGetValue(unit.UnitId, out Unit registered) && registered == unit;

    public bool CanInspect(Unit unit) => GodotObject.IsInstanceValid(unit) && unit.IsInsideTree() && unit.IsVisibleInTree() &&
        !unit.IsQueuedForDeletion() && !unit.IsDying && _localPlayerId != 0 &&
        _units.TryGetValue(unit.UnitId, out Unit registered) && registered == unit;

    public void ToggleSelection(Unit unit)
    {
        if (CanControl(unit)) ApplyCandidates(new List<Unit> { unit }, toggle: true);
    }

    public void SelectSameTypeOnScreen(Unit clicked, bool additive)
    {
        if (!CanControl(clicked) || !GodotObject.IsInstanceValid(Camera)) return;
        var candidates = new List<Unit> { clicked };
        Rect2 screen = GetViewport().GetVisibleRect();
        foreach (Unit unit in _units.Values)
            if (unit != clicked && unit.UnitType == clicked.UnitType && IsOnScreen(unit, screen)) candidates.Add(unit);
        // 더블클릭의 첫 클릭이 이미 선택을 바꿨으므로 Shift+더블클릭은 추가만 합니다.
        ApplyCandidates(candidates, toggle: false, additive: additive);
    }

    public void SaveControlGroup(int number)
    {
        if (number < 1 || number > 9) return;
        ValidateSelection();
        _controlGroups[number] = new HashSet<uint>(_selectedUnitIds);
    }

    public bool RecallControlGroup(int number)
    {
        if (!_controlGroups.TryGetValue(number, out HashSet<uint> ids)) return false;
        var candidates = new List<Unit>();
        foreach (uint id in ids)
            if (_units.TryGetValue(id, out Unit unit) && CanControl(unit)) candidates.Add(unit);
        if (candidates.Count == 0) return false;
        candidates.Sort((left, right) => left.UnitId.CompareTo(right.UnitId));
        ApplyCandidates(candidates, toggle: false);
        return true;
    }

    // 부대 번호 줄(ui/ControlGroupBar.cs)이 읽는 부대 n의 모습: 지금 조종할 수 있는 유닛 수, 가장 많은 종류(같으면 번호가 작은 종류),
    // 지금 선택이 이 부대와 똑같은지. 유닛이 없으면 0입니다.
    public int ControlGroupInfo(int number, out uint leadType, out bool selected)
    {
        leadType = 0;
        selected = false;
        if (!_controlGroups.TryGetValue(number, out HashSet<uint> ids)) return 0;
        var counts = new Dictionary<uint, int>();
        int count = 0;
        foreach (uint id in ids)
            if (_units.TryGetValue(id, out Unit unit) && CanControl(unit))
            {
                count++;
                counts[unit.UnitType] = counts.GetValueOrDefault(unit.UnitType) + 1;
            }
        if (count == 0) return 0;
        leadType = counts.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key).First().Key;
        selected = _selectedUnitIds.Count == count && ids.IsSupersetOf(_selectedUnitIds);
        return count;
    }

    public bool TryGetSelectionCenter(out Vector3 center)
    {
        center = Vector3.Zero;
        int count = 0;
        foreach (uint id in _selectedUnitIds)
            if (_units.TryGetValue(id, out Unit unit) && CanControl(unit)) { center += unit.GlobalPosition; count++; }
        if (count == 0) return false;
        center /= count;
        return true;
    }

    private void ForgetGroupUnit(uint id)
    {
        foreach (HashSet<uint> group in _controlGroups.Values) group.Remove(id);
    }

    // 초상화는 현재 선택 안에서만 좁힙니다. 다른 소유자의 유닛을 선택에 추가하지 않습니다.
    public void SelectFromPortrait(uint id, bool exclude, bool sameType)
    {
        ValidateSelection();
        if (_controlledHeroType.HasValue) return;
        if (!_selectedUnitIds.Contains(id) || !_units.TryGetValue(id, out Unit clicked)) return;
        if (!exclude && !sameType)
        {
            SelectSingle(clicked);
            return;
        }

        bool changed = false;
        foreach (uint selectedId in new List<uint>(_selectedUnitIds))
        {
            Unit unit = _units[selectedId];
            bool matches = sameType ? unit.UnitType == clicked.UnitType : selectedId == id;
            if (exclude ? !matches : matches) continue;
            _selectedUnitIds.Remove(selectedId);
            unit.SetSelected(false);
            changed = true;
        }
        if (_selectedUnitIds.Count == 0) _targetIndicator.Clear();
        if (changed) SelectionChanged?.Invoke();
    }

    public void ClearSelection()
    {
        if (_controlledHeroType.HasValue) { ValidateSelection(); return; }
        bool selectionChanged = _selectedUnitIds.Count > 0 || InspectedUnit != null;
        ClearSelectionCore();
        if (selectionChanged) SelectionChanged?.Invoke();
    }

    private void ClearSelectionCore()
    {
        ClearInspection();
        _targetIndicator.Clear();
        foreach (uint id in _selectedUnitIds)
            if (_units.TryGetValue(id, out Unit unit))
                unit.SetSelected(false);
        _selectedUnitIds.Clear();
    }

    private void ClearInspection()
    {
        if (GodotObject.IsInstanceValid(InspectedUnit)) InspectedUnit.SetSelected(false);
        InspectedUnit = null;
    }

    public void SelectBox(Rect2 rect) => SelectBoxWithMode(rect, false);

    public void SelectBoxWithMode(Rect2 rect, bool toggle)
    {
        var candidates = new List<Unit>();
        foreach (Unit unit in _units.Values)
            if (IsOnScreen(unit, rect)) candidates.Add(unit);
        ApplyCandidates(candidates, toggle);
    }

    private bool IsOnScreen(Unit unit, Rect2 rect)
    {
        if (!CanControl(unit) || !unit.IsVisibleInTree() || !GodotObject.IsInstanceValid(Camera)) return false;
        Vector3 center = unit.GlobalPosition + Vector3.Up;
        return Camera.IsPositionInFrustum(center) && rect.HasPoint(Camera.UnprojectPosition(center));
    }

    private void ApplyCandidates(List<Unit> candidates, bool toggle, bool additive = false)
    {
        if (_controlledHeroType.HasValue) { ValidateSelection(); return; }
        bool inspected = InspectedUnit != null;
        ClearInspection();
        var previousSelection = new HashSet<uint>(_selectedUnitIds);
        bool remove = toggle && candidates.Count > 0 && candidates.TrueForAll(unit => _selectedUnitIds.Contains(unit.UnitId));
        if (!toggle && !additive) ClearSelectionCore();
        else _targetIndicator.Clear();
        foreach (Unit unit in candidates)
            if (remove)
            {
                _selectedUnitIds.Remove(unit.UnitId);
                unit.SetSelected(false);
            }
            else SelectUnit(unit);
        if (inspected || !previousSelection.SetEquals(_selectedUnitIds)) SelectionChanged?.Invoke();
    }

    private bool ValidateSelection(bool notify = true)
    {
        if (_controlledHeroType.HasValue)
        {
            Unit hero = _units.Values.FirstOrDefault(CanControl);
            bool changed = InspectedUnit != null || (hero == null ? _selectedUnitIds.Count != 0
                : _selectedUnitIds.Count != 1 || !_selectedUnitIds.Contains(hero.UnitId));
            if (!changed) return false;
            ClearSelectionCore();
            if (hero != null) SelectUnit(hero);
            if (notify) SelectionChanged?.Invoke();
            return true;
        }
        bool inspectionRemoved = InspectedUnit != null && !CanInspect(InspectedUnit);
        if (inspectionRemoved) ClearInspection();
        int removed = _selectedUnitIds.RemoveWhere(id =>
        {
            if (!_units.TryGetValue(id, out Unit unit))
                return true;
            if (_localPlayerId != 0 && unit.OwnerId == _localPlayerId && !unit.IsQueuedForDeletion())
                return false;
            unit.SetSelected(false);
            return true;
        });
        if (_selectedUnitIds.Count == 0) _targetIndicator.Clear();
        if (notify && (removed > 0 || inspectionRemoved)) SelectionChanged?.Invoke();
        return removed > 0 || inspectionRemoved;
    }

}
