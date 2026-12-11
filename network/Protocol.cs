using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public static class Protocol
{
    public static string BuildUpgradeTownHall(uint buildingId) => FormattableString.Invariant($"UPGRADE_TOWNHALL {buildingId}");
    public static string BuildUpgradeArmy(uint forgeId, bool attack)
        => FormattableString.Invariant($"UPGRADE_ARMY {forgeId} {(attack ? ArmyUpgradeSnapshot.AttackKind : ArmyUpgradeSnapshot.HpKind)}");
    public static string BuildKnightResearch(uint labId) => FormattableString.Invariant($"RESEARCH_KNIGHT_CHARGE {labId}");
    public static string BuildItemDiscountResearch(uint labId) => FormattableString.Invariant($"RESEARCH_ITEM_DISCOUNT {labId}");
    public static string BuildFlameBoostResearch(uint labId) => FormattableString.Invariant($"RESEARCH_FLAME_BOOST {labId}");
    public static string BuildKnightPlateResearch(uint forgeId) => FormattableString.Invariant($"RESEARCH_KNIGHT_PLATE {forgeId}");
    public static string BuildBuyItem(uint itemId) => FormattableString.Invariant($"BUY_ITEM {itemId}");
    public static string BuildSellItem(int slot) => FormattableString.Invariant($"SELL_ITEM {slot}");
    public static string BuildRecall(uint heroId) => FormattableString.Invariant($"RECALL {heroId}");
    public static string BuildPickupCrate(uint heroId, uint crateId)
        => FormattableString.Invariant($"PICKUP_CRATE {heroId} {crateId}");
    public static string BuildDeliverItem(uint crateId, uint workerId)
        => FormattableString.Invariant($"DELIVER_ITEM {crateId} {workerId}");
    public static string BuildTribute(uint heroId, uint eventId)
        => FormattableString.Invariant($"TRIBUTE {heroId} {eventId}");
    public static string BuildCollectGold(uint heroId, uint nuggetId)
        => FormattableString.Invariant($"NUGGET {heroId} {nuggetId}");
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

    public static string BuildMapReady(string hash, PlayerRole role, uint heroType) => role switch
    {
        PlayerRole.Commander => $"MAP_READY {hash} COMMANDER",
        PlayerRole.Hero => FormattableString.Invariant($"MAP_READY {hash} HERO {heroType}"),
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

    public static string BuildConstruct(uint buildingId, uint workerId)
        => FormattableString.Invariant($"CONSTRUCT {buildingId} {workerId}");

    // BUILD 건물타입 x z [노동자ID]: 노동자ID 0이면 빼서 작업판이 가까운 노동자를 고르게 합니다.
    public static string BuildConstruction(uint buildingType, float x, float z, uint workerId)
        => workerId == 0 ? FormattableString.Invariant($"BUILD {buildingType} {x} {z}")
            : FormattableString.Invariant($"BUILD {buildingType} {x} {z} {workerId}");

    // JOB_CANCEL 작업ID: 작업판의 건설·길 작업 취소
    public static string BuildCancelJob(uint jobId) => FormattableString.Invariant($"JOB_CANCEL {jobId}");

    // GATHER_IDLE: 쉬는 노동자 전부 벌목 구역으로
    public const string GatherIdle = "GATHER_IDLE";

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

    // LOG_ZONE(채집)·CLEAR_ZONE(벌목) 1|0 x0 z0 x1 z1: 구역 지정(1)·해제(0). 두 모서리 칸 포함
    public static string BuildZone(ZoneKind kind, bool add, Vector2I from, Vector2I to)
        => FormattableString.Invariant($"{kind switch { ZoneKind.Clear => "CLEAR_ZONE", ZoneKind.Store => "STORE_ZONE", _ => "LOG_ZONE" }} {(add ? 1 : 0)} {from.X} {from.Y} {to.X} {to.Y}");

    // ROAD [노동자ID] cx cz [cx cz ...]: 조각의 왼쪽 아래 칸 번호 목록. 노동자ID 0이면 빼서 작업판이 나눕니다
    public static string BuildRoad(uint workerId, IEnumerable<Vector2I> pieces)
        => "ROAD " + (workerId == 0 ? "" : workerId.ToString(CultureInfo.InvariantCulture) + " ") + string.Join(" ",
            pieces.Select(p => FormattableString.Invariant($"{p.X} {p.Y}")));

    public static string BuildArmyRally(float x, float z) => FormattableString.Invariant($"ARMY_RALLY MOVE {x} {z}");
    // 영웅 호위대(project-w-server docs/hero-escort.md): 새 병력·고른 병력을 아군 영웅에게 붙이고, 영웅은 해산합니다.
    public static string BuildArmyRallyFollow(uint heroPlayerId) => FormattableString.Invariant($"ARMY_RALLY FOLLOW {heroPlayerId}");
    public static string BuildFollow(uint heroUnitId, IEnumerable<uint> unitIds)
        => FormattableString.Invariant($"FOLLOW {heroUnitId} {string.Join(" ", unitIds)}");
    public const string EscortRelease = "ESCORT_RELEASE";
    public static string BuildPumpWorkers(uint buildingId, int count) => FormattableString.Invariant($"PUMP_WORKERS {buildingId} {count}");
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
