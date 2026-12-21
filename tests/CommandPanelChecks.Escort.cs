using System.Linq;
using Godot;

public partial class CommandPanelChecks
{
    // 파일럿 호위대(서버 docs/pilot-escort.md): 생산 패널에서 아군 파일럿을 우클릭하면 병력 랠리가 그 파일럿(ARMY_RALLY FOLLOW 파일럿플레이어ID),
    // 병력을 골라 아군 파일럿을 우클릭하면 FOLLOW 파일럿유닛ID 병력ID…입니다. 함께 고른 크루는 그 자리로 이동하고, 크루만이면 이동,
    // 적 파일럿은 지금처럼 공격입니다. FOLLOW 랠리 선은 지금 보이는 파일럿까지 긋습니다.
    private void CheckEscortOrders()
    {
        Receive("SIGHT UNIT 200 10");
        Receive("SIGHT UNIT 201 10");
        Receive("UNIT 200 110 9 4 3 1");
        Receive("UNIT 201 111 4 6 3 2");
        Unit ally = Units.LiveUnits.Single(unit => unit.UnitId == 110);
        Unit foe = Units.LiveUnits.Single(unit => unit.UnitId == 111);
        Check(Units.AlliedPilot(ally) == ally && Units.AlliedPilot(foe) == null && Units.LivePilotOf(9) == ally && Units.LivePilotOf(4) == foe,
            "An allied hero of another player is an escort target; an enemy hero is not");

        Check(Units.RequestProductionRally(ally, ally.GlobalPosition, false) && _commands[^1] == Protocol.BuildArmyRallyFollow(9),
            "A production-panel right-click on an allied hero points the army rally at that hero's player");
        Check(Units.RequestProductionRally(foe, foe.GlobalPosition, false) && _commands[^1].StartsWith("ARMY_RALLY MOVE "),
            "An enemy hero is only a rally point");

        int sent = _commands.Count;
        Check(Buildings.HandleArmyRally(new[] { "ARMY_RALLY", "FOLLOW", "9" }) && Buildings.ArmyRallyPilot == 9 && Buildings.ArmyRally == null,
            "ARMY_RALLY FOLLOW stores the hero's player");
        Vector3 at = ally.GlobalPosition;
        Check(Buildings.ArmyRallyPoint() == new Vector3(at.X, 0, at.Z), "The follow rally line ends at the hero it follows");
        Check(!Buildings.HandleArmyRally(new[] { "ARMY_RALLY", "FOLLOW", "0" }) && !Buildings.HandleArmyRally(new[] { "ARMY_RALLY", "FOLLOW", "-9" }) &&
            !Buildings.HandleArmyRally(new[] { "ARMY_RALLY", "FOLLOW" }) && Buildings.ArmyRallyPilot == 9,
            "A malformed follow rally is rejected without changing the rally");
        Check(Buildings.HandleArmyRally(new[] { "ARMY_RALLY", "MOVE", "1", "2" }) && Buildings.ArmyRallyPilot == 0 &&
            Buildings.ArmyRally == new Vector3(1, 0, 2), "A point rally replaces the follow rally");
        Check(Buildings.HandleArmyRally(new[] { "ARMY_RALLY", "FOLLOW", "5" }) && Buildings.ArmyRallyPilot == 5 && Buildings.ArmyRallyPoint() == null,
            "A follow rally on a hero we cannot see draws no line");
        Check(Buildings.HandleArmyRally(new[] { "ARMY_RALLY", "CLEAR" }) && Buildings.ArmyRallyPilot == 0 && Buildings.ArmyRallyPoint() == null,
            "ARMY_RALLY CLEAR removes the follow rally");
        Check(_commands.Count == sent, "Receiving the follow rally sends nothing");

        InvokeMain("SelectBox", GetViewport().GetVisibleRect());
        Check(Units.SelectedUnitIds.OrderBy(id => id).SequenceEqual(new uint[] { 101, 102 }), "Box selection takes the worker and the knight, not the heroes");
        sent = _commands.Count;
        Units.RequestContextOrder(ally, at);
        Check(_commands.Count == sent + 2 && _commands[^2] == Protocol.BuildFollow(110, new uint[] { 102 }) &&
            _commands[^1] == Protocol.BuildMove(new uint[] { 101 }, at.X, at.Z),
            "Right-clicking an allied hero attaches the army as its escort and moves the worker there");
        SelectUnit(101);
        sent = _commands.Count;
        Units.RequestContextOrder(ally, at);
        Check(_commands.Count == sent + 1 && _commands[^1] == Protocol.BuildMove(new uint[] { 101 }, at.X, at.Z),
            "Workers alone just move to the hero");
        SelectUnit(102);
        sent = _commands.Count;
        Units.RequestContextOrder(foe, foe.GlobalPosition);
        Check(_commands.Count == sent + 1 && _commands[^1] == Protocol.BuildAttack(111, new uint[] { 102 }), "An enemy hero is still attacked");

        InvokeMain("ClearSelection");
        Receive("REMOVE 110");
        Receive("REMOVE 111");
    }
}
