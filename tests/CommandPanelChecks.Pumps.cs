using Godot;

public partial class CommandPanelChecks
{
    // 시추탑·석탄 시추기 인원(PUMP_STAFF/PUMP_WORKERS): 서버 값을 받기 전에는 잠기고, Q·W는 목표를 하나씩 바꿔 보내며
    // 서버가 준 최대와 0에서 멈춥니다. 잘못되거나 남의 메시지는 무시하고, 지휘관이 아니면 보내지 않습니다.
    private void CheckPumpStaff()
    {
        BeginSession(9, 1);
        Receive("BUILDING 7 9500 1 -20 20 0");
        Receive("BUILDING 10 9501 2 20 20 0");
        SelectBuilding(9500);
        Check(Caption(7).StartsWith(Cap("인원 늘리기", "Q")) &&
            Caption(8).StartsWith(Cap("인원 줄이기", "W")) && _slots[7].Disabled && _slots[8].Disabled,
            "A derrick shows the staff buttons, locked until the server's PUMP_STAFF");
        Receive("PUMP_STAFF 9500 2 1 3");
        Check(!_slots[7].Disabled && !_slots[8].Disabled && Caption(7).EndsWith(" 1/2"), "PUMP_STAFF unlocks both buttons and shows working/wanted");
        int sent = _commands.Count;
        _slots[7].EmitSignal(BaseButton.SignalName.Pressed);
        _slots[8].EmitSignal(BaseButton.SignalName.Pressed);
        Check(_commands.Count == sent + 2 && _commands[^2] == "PUMP_WORKERS 9500 3" && _commands[^1] == "PUMP_WORKERS 9500 1",
            "Q asks for one more worker and W for one fewer");
        Receive("PUMP_STAFF 9500 3 3 3");
        Check(_slots[7].Disabled && !_slots[8].Disabled, "The server's maximum locks Q");
        Receive("PUMP_STAFF 9500 0 0 3");
        Check(!_slots[7].Disabled && _slots[8].Disabled, "Zero locks W");
        Receive("PUMP_STAFF 9500 4 0 3");
        Receive("PUMP_STAFF 9500 x 0 3");
        Receive("PUMP_STAFF 9501 5 5 8");
        Check(Buildings.TryGetBuilding(9500, out Building derrick) && derrick.Staff == new PumpStaff(0, 0, 3) &&
            Buildings.TryGetBuilding(9501, out Building enemy) && enemy.Staff == null,
            "Malformed lines and an enemy pump's staff are ignored");
        CheckPumpBadges(derrick);
        sent = _commands.Count;
        Receive("WELCOME 9 1 HERO 200");
        SelectBuilding(9500);
        Check(!Units.RequestPumpStaff(derrick, 1) && _commands.Count == sent, "Only the commander sets a pump's staff");
        Receive("WELCOME 9 2 COMMANDER");
        Check(derrick.Staff == null, "Changing team forgets the old team's staff");
    }


    // 시추탑 위 [-] [N] [+](PumpStaffBadges): 선택하지 않아도 우리 펌프의 목표를 하나씩 바꿔 보내고, 적 펌프에는 없습니다.
    private void CheckPumpBadges(Building derrick)
    {
        Receive("PUMP_STAFF 9500 2 1 3");
        InvokeMain("ClearSelection");
        InvokeMain("MoveCameraFromMinimap", derrick.GlobalPosition);
        PumpBadges.Refresh();
        Check(PumpBadges.IsShown(9500) && PumpBadges.CountText(9500) == "2" && !PumpBadges.IsShown(9501),
            "Our derrick on screen shows its wanted staff above it; an enemy pump shows none");
        int sent = _commands.Count;
        Check(PumpBadges.Step(9500, 1) && PumpBadges.Step(9500, -1) && !PumpBadges.Step(9501, 1),
            "The badge buttons work without selecting the derrick, never on an enemy pump");
        Check(_commands.Count == sent + 2 && _commands[^2] == "PUMP_WORKERS 9500 3" && _commands[^1] == "PUMP_WORKERS 9500 1",
            "[+] asks for one more worker and [-] for one fewer");
        Receive("PUMP_STAFF 9500 3 3 3");
        sent = _commands.Count;
        Check(!PumpBadges.Step(9500, 1) && _commands.Count == sent, "The server's maximum stops [+]");
        Receive("PUMP_STAFF 9500 0 0 3");
    }
}
