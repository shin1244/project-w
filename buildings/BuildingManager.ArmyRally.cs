using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

// ARMY_RALLY CLEAR | MOVE x z | FOLLOW 영웅플레이어ID: 지휘관의 병력 공용 랠리(그 지휘관에게만). 인력 사무소·공장에 건물 랠리가
// 없으면 새 병력이 여기로 가고, FOLLOW면 그 아군 영웅의 호위대가 됩니다. 생산 패널을 보는 동안에는 병력 랠리를 흰 선(FOLLOW는
// 지금 보이는 영웅까지), HQ의 노동자 랠리를 주황 선으로 모두 그립니다.
public partial class BuildingManager
{
    public static readonly Color ArmyRallyColor = new("f2efe6");
    public static readonly Color WorkerRallyColor = new("ff9a3c");

    public Vector3? ArmyRally { get; private set; }
    public uint ArmyRallyHero { get; private set; } // FOLLOW의 영웅 플레이어 ID. 0이면 지점 랠리이거나 없음
    public event Action ArmyRallyChanged;
    private readonly List<RallyMarker> _overviewMarkers = new();
    private bool _rallyOverview;
    private double _overviewClock;

    public bool HandleArmyRally(string[] parts)
    {
        Vector3? next = null;
        uint hero = 0;
        if (parts.Length == 2 && parts[1] == "CLEAR") next = null;
        else if (parts.Length == 3 && parts[1] == "FOLLOW" && uint.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out hero) && hero != 0)
            next = null;
        else if (parts.Length == 4 && parts[1] == "MOVE" &&
            float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) && float.IsFinite(x) &&
            float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) && float.IsFinite(z))
            next = new Vector3(x, 0, z);
        else return false;
        if (ArmyRally == next && ArmyRallyHero == hero) return true;
        ArmyRally = next;
        ArmyRallyHero = hero;
        ArmyRallyChanged?.Invoke();
        RefreshRallyOverview();
        return true;
    }

    private void ClearArmyRally()
    {
        if (ArmyRally == null && ArmyRallyHero == 0) return;
        ArmyRally = null;
        ArmyRallyHero = 0;
        ArmyRallyChanged?.Invoke();
        RefreshRallyOverview();
    }

    // 생산 패널을 보는 동안 우리 생산 건물의 랠리를 모두 그립니다.
    public void SetRallyOverview(bool on)
    {
        _rallyOverview = on;
        RefreshRallyOverview();
    }

    // 랠리 선(건물에서 랠리까지). 병력 건물은 자기 랠리가 없으면 공용 랠리로 긋습니다.
    public List<(Building From, Vector3 To, bool Worker)> RallyOverviewLines()
    {
        var lines = new List<(Building, Vector3, bool)>();
        if (!_rallyOverview || _localTeam == 0) return lines;
        foreach (Building b in _buildings.Values)
        {
            if (!GodotObject.IsInstanceValid(b) || b.IsQueuedForDeletion() || b.SideId != _localTeam || !b.IsProducer) continue;
            bool worker = b.BuildingType == BuildingCatalog.TownHall;
            Vector3? to = b.Rally is RallySnapshot { Enabled: true } rally ? rally.Position : worker ? null : ArmyRallyPoint();
            if (to is Vector3 point) lines.Add((b, point, worker));
        }
        lines.Sort((a, b) => a.Item1.BuildingId.CompareTo(b.Item1.BuildingId));
        return lines;
    }

    // 병력 공용 랠리가 가리키는 지금 지점. FOLLOW는 그 영웅이 보일 때만 영웅 발밑입니다.
    public Vector3? ArmyRallyPoint()
    {
        if (ArmyRallyHero == 0) return ArmyRally;
        if (!GodotObject.IsInstanceValid(Units) || Units.LiveHeroOf(ArmyRallyHero) is not Unit hero) return null;
        Vector3 at = hero.GlobalPosition;
        return new Vector3(at.X, 0, at.Z);
    }

    private void RefreshRallyOverview()
    {
        List<(Building From, Vector3 To, bool Worker)> lines = RallyOverviewLines();
        while (_overviewMarkers.Count < lines.Count)
        {
            var marker = new RallyMarker { Name = $"RallyOverview{_overviewMarkers.Count}" };
            AddChild(marker);
            _overviewMarkers.Add(marker);
        }
        for (int i = 0; i < _overviewMarkers.Count; i++)
        {
            if (i >= lines.Count) { _overviewMarkers[i].Visible = false; continue; }
            (Building from, Vector3 to, bool worker) = lines[i];
            _overviewMarkers[i].ShowLine(from.GlobalPosition, to, worker ? WorkerRallyColor : ArmyRallyColor);
        }
    }

    public int VisibleRallyOverviewMarkers
    {
        get
        {
            int count = 0;
            foreach (RallyMarker marker in _overviewMarkers) if (marker.Visible) count++;
            return count;
        }
    }

    // 건물이 생기고 사라지거나 완성되는 것을 따로 듣지 않고, 보는 동안 0.25초마다 다시 그립니다.
    private void UpdateRallyOverview(double delta)
    {
        if (!_rallyOverview) return;
        _overviewClock += delta;
        if (_overviewClock < .25) return;
        _overviewClock = 0;
        RefreshRallyOverview();
    }
}
