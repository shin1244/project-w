using Godot;
using System;
using System.Collections.Generic;

public static class Protocol
{
    public static string BuildUpgradeTownHall(uint buildingId) => FormattableString.Invariant($"UPGRADE_TOWNHALL {buildingId}");
    public static string BuildUpgradeArmy(uint forgeId, bool attack)
        => FormattableString.Invariant($"UPGRADE_ARMY {forgeId} {(attack ? ArmyUpgradeSnapshot.AttackKind : ArmyUpgradeSnapshot.HpKind)}");
    public static string BuildItemDiscountResearch(uint labId) => FormattableString.Invariant($"RESEARCH_ITEM_DISCOUNT {labId}");
    public static string BuildRammerPlateResearch(uint forgeId) => FormattableString.Invariant($"RESEARCH_KNIGHT_PLATE {forgeId}");
    public static string BuildBuyItem(uint itemId) => FormattableString.Invariant($"BUY_ITEM {itemId}");
    public static string BuildSellItem(int slot) => FormattableString.Invariant($"SELL_ITEM {slot}");
    public static string BuildRecall(uint pilotId) => FormattableString.Invariant($"RECALL {pilotId}");
    public static string BuildPickupCrate(uint pilotId, uint crateId)
        => FormattableString.Invariant($"PICKUP_CRATE {pilotId} {crateId}");
    public static string BuildDeliverItem(uint crateId, uint crewId)
        => FormattableString.Invariant($"DELIVER_ITEM {crateId} {crewId}");
    public static string BuildTribute(uint pilotId, uint eventId)
        => FormattableString.Invariant($"TRIBUTE {pilotId} {eventId}");
    public static string BuildCollectGold(uint pilotId, uint nuggetId)
        => FormattableString.Invariant($"NUGGET {pilotId} {nuggetId}");
    // SIGNAL kind x z [target]: a ping for teammates (project-w-server docs/signals.md).
    public static string BuildSignal(TeamSignalKind kind, float x, float z, uint targetId) => targetId == 0
        ? FormattableString.Invariant($"SIGNAL {TeamSignalKinds.Wire(kind)} {x} {z}")
        : FormattableString.Invariant($"SIGNAL {TeamSignalKinds.Wire(kind)} {x} {z} {targetId}");

    public static string BuildTargetSkill(int slot, uint targetId)
        => FormattableString.Invariant($"SKILL {slot} {targetId}");
    public static string BuildPointSkill(int slot, float x, float z)
        => FormattableString.Invariant($"SKILL {slot} {x} {z}");
    public static string BuildUpgradeSkill(int slot) => FormattableString.Invariant($"UPGRADE_SKILL {slot}");
    public static string BuildSelfSkill(int slot)
        => FormattableString.Invariant($"SKILL {slot}");

    public static string BuildMapReady(string hash, PlayerRole role, uint pilotType) => role switch
    {
        PlayerRole.Commander => $"MAP_READY {hash} COMMANDER",
        PlayerRole.Pilot => FormattableString.Invariant($"MAP_READY {hash} HERO {pilotType}"),
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };

    public static string BuildStop(IEnumerable<uint> unitIds)
        => $"STOP {string.Join(" ", unitIds)}";

    public static string BuildHold(IEnumerable<uint> unitIds)
        => $"HOLD {string.Join(" ", unitIds)}";

    public static string BuildSiege(bool deploy, IEnumerable<uint> unitIds)
        => $"SIEGE {(deploy ? 1 : 0)} {string.Join(" ", unitIds)}";

    public static string BuildRallyMove(uint buildingId, float x, float z)
        => FormattableString.Invariant($"RALLY {buildingId} MOVE {x} {z}");
    public static string BuildRallyGather(uint buildingId, uint resourceId)
        => FormattableString.Invariant($"RALLY {buildingId} GATHER {resourceId}");
    public static string BuildRallyClear(uint buildingId)
        => FormattableString.Invariant($"RALLY {buildingId} CLEAR");
    public static string BuildCancelTrain(uint buildingId, uint jobId)
        => FormattableString.Invariant($"CANCEL_TRAIN {buildingId} {jobId}");

    public static string BuildCancelConstruction(uint buildingId)
        => FormattableString.Invariant($"CANCEL_BUILD {buildingId}");

    public static string BuildConstruct(uint buildingId, uint crewId)
        => FormattableString.Invariant($"CONSTRUCT {buildingId} {crewId}");

    // BUILD 건물타입 x z [크루ID]: 크루ID 0이면 빼서 작업판이 가까운 크루를 고르게 합니다.
    public static string BuildConstruction(uint buildingType, float x, float z, uint crewId)
        => crewId == 0 ? FormattableString.Invariant($"BUILD {buildingType} {x} {z}")
            : FormattableString.Invariant($"BUILD {buildingType} {x} {z} {crewId}");

    // JOB_CANCEL 작업ID: 작업판의 건설·길 작업 취소
    public static string BuildCancelJob(uint jobId) => FormattableString.Invariant($"JOB_CANCEL {jobId}");

    // GATHER_IDLE: 쉬는 크루 전부 벌목 구역으로
    public const string GatherIdle = "GATHER_IDLE";
    // WORKER_TARGET n: 크루가 n보다 적으면 서버가 HQ에서 크루를 자동 생산합니다(0이면 끔).
    public static string BuildCrewTarget(int target) => FormattableString.Invariant($"WORKER_TARGET {target}");

    // TRAIN 건물ID 유닛타입. 요청자의 ID는 서버 접속 정보로 판별합니다.
    public static string BuildTrain(uint buildingId, uint unitType)
    {
        return FormattableString.Invariant($"TRAIN {buildingId} {unitType}");
    }

    // ATTACK 대상ID 내유닛ID... (줄바꿈은 NetClient.Send에서 붙입니다.)
    public static string BuildAttack(uint targetId, IEnumerable<uint> unitIds)
    {
        return FormattableString.Invariant($"ATTACK {targetId} {string.Join(" ", unitIds)}");
    }

    public static string BuildMove(IEnumerable<uint> unitIds, float x, float z)
    {
        string ids = string.Join(" ", unitIds);

        return FormattableString.Invariant($"MOVE {x} {z} {ids}");
    }

    public static string BuildGather(uint targetId, IEnumerable<uint> unitIds)
    {
        return FormattableString.Invariant($"GATHER {targetId} {string.Join(" ", unitIds)}");
    }

    // LOG_ZONE(채집)·STORE_ZONE(저장) 1|0 x0 z0 x1 z1: 구역 지정(1)·해제(0). 두 모서리 칸 포함
    public static string BuildZone(ZoneKind kind, bool add, Vector2I from, Vector2I to)
        => FormattableString.Invariant($"{(kind == ZoneKind.Store ? "STORE_ZONE" : "LOG_ZONE")} {(add ? 1 : 0)} {from.X} {from.Y} {to.X} {to.Y}");

    public static string BuildArmyRally(float x, float z) => FormattableString.Invariant($"ARMY_RALLY MOVE {x} {z}");
    // 파일럿 호위대(project-w-server docs/pilot-escort.md): 새 병력·고른 병력을 아군 파일럿에게 붙이고, 파일럿은 해산합니다.
    public static string BuildArmyRallyFollow(uint pilotPlayerId) => FormattableString.Invariant($"ARMY_RALLY FOLLOW {pilotPlayerId}");
    public static string BuildFollow(uint pilotUnitId, IEnumerable<uint> unitIds)
        => FormattableString.Invariant($"FOLLOW {pilotUnitId} {string.Join(" ", unitIds)}");
    public const string EscortRelease = "ESCORT_RELEASE";
    public static string BuildPumpCrews(uint buildingId, int count) => FormattableString.Invariant($"PUMP_WORKERS {buildingId} {count}");
    public static string BuildTunnelExit(uint tunnelId, float x, float z)
        => FormattableString.Invariant($"TUNNEL_EXIT {tunnelId} {x} {z}");

    public static string BuildTunnel(uint tunnelId, IEnumerable<uint> unitIds)
        => FormattableString.Invariant($"TUNNEL {tunnelId} {string.Join(" ", unitIds)}");

    public static string BuildReturn(uint dropoffId, IEnumerable<uint> unitIds)
        => FormattableString.Invariant($"RETURN {dropoffId} {string.Join(" ", unitIds)}");

    public static string BuildAttackMove(IEnumerable<uint> unitIds, float x, float z)
    {
        return FormattableString.Invariant($"ATTACK_MOVE {x} {z} {string.Join(" ", unitIds)}");
    }
}
