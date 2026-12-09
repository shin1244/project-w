using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

// ARMY_RALLY CLEAR | MOVE x z: 지휘관의 병력 공용 랠리(그 지휘관에게만). 인력 사무소·공장에 건물 랠리가 없으면 새 병력이
// 여기로 갑니다. 생산 패널을 보는 동안에는 병력 랠리를 흰 선, HQ의 노동자 랠리를 주황 선으로 모두 그립니다.
public partial class BuildingManager
{
    public static readonly Color ArmyRallyColor = new("f2efe6");
    public static readonly Color WorkerRallyColor = new("ff9a3c");

    public Vector3? ArmyRally { get; private set; }
    public event Action ArmyRallyChanged;
    private readonly List<RallyMarker> _overviewMarkers = new();
    private bool _rallyOverview;
    private double _overviewClock;

    public bool HandleArmyRally(string[] parts)
    {
        Vector3? next;
        if (parts.Length == 2 && parts[1] == "CLEAR") next = null;
        else if (parts.Length == 4 && parts[1] == "MOVE" &&
            float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) && float.IsFinite(x) &&
            float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) && float.IsFinite(z))
            next = new Vector3(x, 0, z);
        else return false;
        if (ArmyRally == next) return true;
        ArmyRally = next;
        ArmyRallyChanged?.Invoke();
        RefreshRallyOverview();
        return true;
    }

    private void ClearArmyRally()
    {
        if (ArmyRally == null) return;
        ArmyRally = null;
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
            Vector3? to = b.Rally is RallySnapshot { Enabled: true } rally ? rally.Position : worker ? null : ArmyRally;
            if (to is Vector3 point) lines.Add((b, point, worker));
        }
        lines.Sort((a, b) => a.Item1.BuildingId.CompareTo(b.Item1.BuildingId));
        return lines;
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
