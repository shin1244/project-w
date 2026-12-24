using Godot;
using System;
using System.Collections.Generic;

// Builds the commands. The fields and their order are the server's internal/wire/schema.txt.
public static class Protocol
{
    private static ClientCommand New(CommandKind kind) => new(kind);

    public static ClientCommand BuildMapReady(string hash, PlayerRole role, uint pilotType) => role switch
    {
        PlayerRole.Commander => New(CommandKind.MapReady).Text(hash).Word(0),
        PlayerRole.Pilot => New(CommandKind.MapReady).Text(hash).Word(1).UInt(pilotType),
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };
    // The seat the lobby gave this player.
    public static ClientCommand BuildMapReady(string hash, string ticket) => New(CommandKind.MapReady).Text(hash).Word(2).Text(ticket);
    public static ClientCommand BuildLoaded() => New(CommandKind.Loaded);
    public static ClientCommand BuildPing() => New(CommandKind.Ping);
    public static ClientCommand BuildLeave() => New(CommandKind.Leave);

    public static ClientCommand BuildMove(IEnumerable<uint> unitIds, float x, float z) => New(CommandKind.Move).Float(x, z).Ids(unitIds);
    public static ClientCommand BuildAttackMove(IEnumerable<uint> unitIds, float x, float z) => New(CommandKind.AttackMove).Float(x, z).Ids(unitIds);
    public static ClientCommand BuildAttack(uint targetId, IEnumerable<uint> unitIds) => New(CommandKind.Attack).UInt(targetId).Ids(unitIds);
    public static ClientCommand BuildStop(IEnumerable<uint> unitIds) => New(CommandKind.Stop).Ids(unitIds);
    public static ClientCommand BuildHold(IEnumerable<uint> unitIds) => New(CommandKind.Hold).Ids(unitIds);
    public static ClientCommand BuildSiege(bool deploy, IEnumerable<uint> unitIds) => New(CommandKind.Siege).Bool(deploy).Ids(unitIds);
    public static ClientCommand BuildTunnel(uint tunnelId, IEnumerable<uint> unitIds) => New(CommandKind.Tunnel).UInt(tunnelId).Ids(unitIds);
    public static ClientCommand BuildGather(uint targetId, IEnumerable<uint> unitIds) => New(CommandKind.Gather).UInt(targetId).Ids(unitIds);
    public static ClientCommand BuildReturn(uint dropoffId, IEnumerable<uint> unitIds) => New(CommandKind.Return).UInt(dropoffId).Ids(unitIds);
    // 파일럿 호위대(project-w-server docs/pilot-escort.md): 새 병력·고른 병력을 아군 파일럿에게 붙이고, 파일럿은 해산합니다.
    public static ClientCommand BuildFollow(uint pilotUnitId, IEnumerable<uint> unitIds) => New(CommandKind.Follow).UInt(pilotUnitId).Ids(unitIds);
    public static ClientCommand BuildEscortRelease() => New(CommandKind.EscortRelease);
    // 쉬는 크루 전부 벌목 구역으로
    public static ClientCommand BuildGatherIdle() => New(CommandKind.GatherIdle);

    // 크루ID 0이면 작업판이 가까운 크루를 고릅니다.
    public static ClientCommand BuildConstruction(uint buildingType, float x, float z, uint crewId) =>
        New(CommandKind.Build).UInt(buildingType).Float(x, z).UInt(crewId);
    public static ClientCommand BuildConstruct(uint buildingId, uint crewId) => New(CommandKind.Construct).UInt(buildingId, crewId);
    public static ClientCommand BuildCancelConstruction(uint buildingId) => New(CommandKind.CancelBuild).UInt(buildingId);
    public static ClientCommand BuildTunnelExit(uint tunnelId, float x, float z) => New(CommandKind.TunnelExit).UInt(tunnelId).Float(x, z);
    // 요청자의 ID는 서버 접속 정보로 판별합니다.
    public static ClientCommand BuildTrain(uint buildingId, uint unitType) => New(CommandKind.Train).UInt(buildingId, unitType);
    public static ClientCommand BuildCancelTrain(uint buildingId, uint jobId) => New(CommandKind.CancelTrain).UInt(buildingId, jobId);
    public static ClientCommand BuildRallyClear(uint buildingId) => New(CommandKind.Rally).UInt(buildingId).Word(0);
    public static ClientCommand BuildRallyMove(uint buildingId, float x, float z) => New(CommandKind.Rally).UInt(buildingId).Word(1).Float(x, z);
    public static ClientCommand BuildRallyGather(uint buildingId, uint resourceId) => New(CommandKind.Rally).UInt(buildingId).Word(2).UInt(resourceId);
    public static ClientCommand BuildArmyRally(float x, float z) => New(CommandKind.ArmyRally).Word(1).Float(x, z);
    public static ClientCommand BuildArmyRallyFollow(uint pilotPlayerId) => New(CommandKind.ArmyRally).Word(2).UInt(pilotPlayerId);
    // 크루가 이 수보다 적으면 서버가 HQ에서 크루를 자동 생산합니다(0이면 끔).
    public static ClientCommand BuildCrewTarget(int target) => New(CommandKind.CrewTarget).UInt((uint)target);
    public static ClientCommand BuildPumpCrews(uint buildingId, int count) => New(CommandKind.PumpCrews).UInt(buildingId, (uint)count);
    // 작업판의 건설·길 작업 취소
    public static ClientCommand BuildCancelJob(uint jobId) => New(CommandKind.JobCancel).UInt(jobId);
    // 구역 지정(add)·해제. 두 모서리 칸 포함
    public static ClientCommand BuildZone(ZoneKind kind, bool add, Vector2I from, Vector2I to) =>
        New(kind == ZoneKind.Store ? CommandKind.StoreZone : CommandKind.LogZone).Bool(add).Int(from.X, from.Y, to.X, to.Y);

    public static ClientCommand BuildUpgradeTownHall(uint buildingId) => New(CommandKind.UpgradeTownhall).UInt(buildingId);
    public static ClientCommand BuildUpgradeArmy(uint forgeId, bool attack) => New(CommandKind.UpgradeArmy).UInt(forgeId).Word(attack ? 0 : 1);
    public static ClientCommand BuildRammerPlateResearch(uint forgeId) => New(CommandKind.ResearchRammerPlate).UInt(forgeId);
    public static ClientCommand BuildItemDiscountResearch(uint labId) => New(CommandKind.ResearchItemDiscount).UInt(labId);
    // 기어 편성. revision이 서버의 지금 값과 다르면 거절됩니다.
    public static ClientCommand BuildGearSet(int lane, uint revision, int slot, uint unitType) =>
        New(CommandKind.GearSet).UInt((uint)lane, revision, (uint)slot, unitType);
    public static ClientCommand BuildGearAdd(int lane, uint revision, uint unitType) => New(CommandKind.GearAdd).UInt((uint)lane, revision, unitType);
    public static ClientCommand BuildGearMove(int lane, uint revision, int from, int to) =>
        New(CommandKind.GearMove).UInt((uint)lane, revision, (uint)from, (uint)to);

    public static ClientCommand BuildSelfSkill(int slot) => New(CommandKind.Skill).UInt((uint)slot).Word(0);
    public static ClientCommand BuildTargetSkill(int slot, uint targetId) => New(CommandKind.Skill).UInt((uint)slot).Word(1).UInt(targetId);
    public static ClientCommand BuildPointSkill(int slot, float x, float z) => New(CommandKind.Skill).UInt((uint)slot).Word(2).Float(x, z);
    public static ClientCommand BuildUpgradeSkill(int slot) => New(CommandKind.UpgradeSkill).UInt((uint)slot);
    public static ClientCommand BuildRecall(uint pilotId) => New(CommandKind.Recall).UInt(pilotId);
    public static ClientCommand BuildBuyItem(uint itemId) => New(CommandKind.BuyItem).UInt(itemId);
    public static ClientCommand BuildSellItem(int slot) => New(CommandKind.SellItem).UInt((uint)slot);
    public static ClientCommand BuildDeliverItem(uint crateId, uint crewId) => New(CommandKind.DeliverItem).UInt(crateId).Ids(new[] { crewId });
    public static ClientCommand BuildPickupCrate(uint pilotId, uint crateId) => New(CommandKind.PickupCrate).UInt(pilotId, crateId);
    public static ClientCommand BuildTribute(uint pilotId, uint eventId) => New(CommandKind.Tribute).UInt(pilotId, eventId);
    public static ClientCommand BuildCollectGold(uint pilotId, uint nuggetId) => New(CommandKind.Nugget).UInt(pilotId, nuggetId);
    // A ping for teammates (project-w-server docs/signals.md); target 0 marks only the point.
    public static ClientCommand BuildSignal(TeamSignalKind kind, float x, float z, uint targetId) =>
        New(CommandKind.Signal).Word((int)kind).Float(x, z).UInt(targetId);
}
