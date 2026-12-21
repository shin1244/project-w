using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

// ARMY_RALLY CLEAR | MOVE x z | FOLLOW 파일럿플레이어ID: 지휘관의 병력 공용 랠리(그 지휘관에게만). 인력 사무소·공장에 건물 랠리가
// 없으면 새 병력이 여기로 가고, FOLLOW면 그 아군 파일럿의 호위대가 됩니다. 생산 패널을 보는 동안에는 병력 랠리를 흰 선(FOLLOW는
// 지금 보이는 파일럿까지), HQ의 크루 랠리를 주황 선으로 모두 그립니다.
public partial class BuildingManager
{
    public static readonly Color ArmyRallyColor = new("f2efe6");
    public static readonly Color CrewRallyColor = new("ff9a3c");

    public Vector3? ArmyRally { get; private set; }
    public uint ArmyRallyPilot { get; private set; } // FOLLOW의 파일럿 플레이어 ID. 0이면 지점 랠리이거나 없음
    public event Action ArmyRallyChanged;
    private readonly List<RallyMarker> _overviewMarkers = new();
    private bool _rallyOverview;
    private double _overviewClock;

    public bool HandleArmyRally(string[] parts)
    {
        Vector3? next = null;
        uint pilot = 0;
        if (parts.Length == 2 && parts[1] == "CLEAR") next = null;
        else if (parts.Length == 3 && parts[1] == "FOLLOW" && uint.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out pilot) && pilot != 0)
            next = null;
        else if (parts.Length == 4 && parts[1] == "MOVE" &&
            float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) && float.IsFinite(x) &&
            float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) && float.IsFinite(z))
            next = new Vector3(x, 0, z);
        else return false;
        if (ArmyRally == next && ArmyRallyPilot == pilot) return true;
        ArmyRally = next;
        ArmyRallyPilot = pilot;
        ArmyRallyChanged?.Invoke();
        RefreshRallyOverview();
        return true;
    }

    private void ClearArmyRally()
    {
        if (ArmyRally == null && ArmyRallyPilot == 0) return;
        ArmyRally = null;
        ArmyRallyPilot = 0;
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
    public List<(Building From, Vector3 To, bool Crew)> RallyOverviewLines()
    {
        var lines = new List<(Building, Vector3, bool)>();
        if (!_rallyOverview || _localTeam == 0) return lines;
        foreach (Building b in _buildings.Values)
        {
            if (!GodotObject.IsInstanceValid(b) || b.IsQueuedForDeletion() || b.SideId != _localTeam || !b.IsProducer) continue;
            bool crew = b.BuildingType == BuildingCatalog.TownHall;
            Vector3? to = b.Rally is RallySnapshot { Enabled: true } rally ? rally.Position : crew ? null : ArmyRallyPoint();
            if (to is Vector3 point) lines.Add((b, point, crew));
        }
        lines.Sort((a, b) => a.Item1.BuildingId.CompareTo(b.Item1.BuildingId));
        return lines;
    }

    // 병력 공용 랠리가 가리키는 지금 지점. FOLLOW는 그 파일럿이 보일 때만 파일럿 발밑입니다.
    public Vector3? ArmyRallyPoint()
    {
        if (ArmyRallyPilot == 0) return ArmyRally;
        if (!GodotObject.IsInstanceValid(Units) || Units.LivePilotOf(ArmyRallyPilot) is not Unit pilot) return null;
        Vector3 at = pilot.GlobalPosition;
        return new Vector3(at.X, 0, at.Z);
    }

    private void RefreshRallyOverview()
    {
        List<(Building From, Vector3 To, bool Crew)> lines = RallyOverviewLines();
        while (_overviewMarkers.Count < lines.Count)
        {
            var marker = new RallyMarker { Name = $"RallyOverview{_overviewMarkers.Count}" };
            AddChild(marker);
            _overviewMarkers.Add(marker);
        }
        for (int i = 0; i < _overviewMarkers.Count; i++)
        {
            if (i >= lines.Count) { _overviewMarkers[i].Visible = false; continue; }
            (Building from, Vector3 to, bool crew) = lines[i];
            _overviewMarkers[i].ShowLine(from.GlobalPosition, to, crew ? CrewRallyColor : ArmyRallyColor);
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
