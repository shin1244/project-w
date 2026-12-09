using System;
using System.Globalization;
using Godot;

// PUMP_STAFF 건물ID 목표 지금 최대: 우리 시추탑·석탄 시추기의 일할 노동자 수(PUMP_WORKERS로 정함)와 지금 일하는 수.
// 같은 팀에게만 오고, 서버가 노동자를 보내고 내보냅니다. 클라이언트는 패널에 보여 주기만 합니다.
public partial class BuildingManager
{
    public event Action PumpStaffChanged;

    public static bool IsPump(uint type) => type is BuildingCatalog.OilDerrick or BuildingCatalog.CoalDrill;

    public bool HandlePumpStaff(string[] parts)
    {
        if (parts.Length != 5 ||
            !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint id) ||
            !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int wanted) ||
            !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int working) ||
            !int.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out int most) || wanted > most) return false;
        if (!_buildings.TryGetValue(id, out Building pump) || !IsPump(pump.BuildingType) || _localTeam == 0 || pump.SideId != _localTeam)
            return true; // 모르는 건물(아직 못 받았거나 이미 사라짐)이면 무시합니다.
        var staff = new PumpStaff(wanted, working, most);
        if (pump.Staff == staff) return true;
        pump.Staff = staff;
        PumpStaffChanged?.Invoke();
        return true;
    }
}

public readonly record struct PumpStaff(int Wanted, int Working, int Max);
