using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

// 에테르 분출구·떨어진 가스통(ETHER, ETHER_REMOVE): 서버 메시지만으로 나타나고, 크루를 고른 지휘관의 우클릭은
// GATHER 하나만 보내며, 파일럿은 보내지 않는다. 채취·반납·가로채기 판정은 서버 검사 범위다.
public partial class EtherChecks : Main
{
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly List<string> _commands = new();

    public override async void _Ready()
    {
        try
        {
            CheckSnapshots();
            var net = GetNode<NetClient>("/root/Net");
            using var wire = new MemoryStream();
            using var writer = new StreamWriter(wire, new UTF8Encoding(false)) { AutoFlush = true };
            typeof(NetClient).GetField("_writer", Private).SetValue(net, writer);
            typeof(Main).GetField("_net", Private).SetValue(this, net);
            InvokeMain("ConnectInput");
            Units.CommandRequested += command => _commands.Add(command);
            Fog.Configure(Map);

            Receive($"MAP 3 {Map.MapHash}"); Receive("WORLD_READY"); Receive("WELCOME 7 1 COMMANDER");
            Receive("UNIT 0 101 7 -3 0 1");
            Receive("TICK 1000");
            Receive("ETHER 50 0 0.00 0.00 0 0");
            await Flush();
            Check(Ether.TryGetValue(50, out var vent) && !vent.Available, "A dormant vent is shown but offers no target");
            Units.Camera.Size = 20;
            CameraNavigation.FocusGround(Units.Camera, Vector3.Zero);
            Units.SelectSingle(UnitOf(101));
            RightClickAt(vent.GlobalPosition + Vector3.Up * .3f);
            await Flush();
            Check(!_commands.Any(c => c.StartsWith("GATHER")), "A dormant vent never sends GATHER");

            Receive("ETHER 50 0 0.00 0.00 0 1300");
            Receive("TICK 1001");
            await Flush();
            Check(vent.Available && vent.Snapshot.Warned(1001), "An announced vent becomes a target before it erupts");
            Receive("ETHER 50 0 0.00 0.00 50 0");
            await Flush();
            int before = _commands.Count;
            RightClickAt(vent.GlobalPosition + Vector3.Up * .3f);
            await Flush();
            Check(_commands.Skip(before).SequenceEqual(new[] { "GATHER 50 101" }),
                "A commander's right-click with a crew sends exactly one GATHER to the vent");
            Check(vent.Snapshot.Amount == 50, "A click never changes the gas before the server does");

            Receive("ETHER 60 1 4.00 0.00 10 0");
            await Flush();
            Check(Ether.TryGetValue(60, out var canister) && canister.Available && canister.Snapshot.Canister,
                "A dropped canister appears for everyone");
            Receive("ETHER_REMOVE 60");
            await Flush();
            Check(!Ether.ContainsKey(60), "A picked-up canister is removed");

            Receive($"MAP 3 {Map.MapHash}");
            await Flush();
            Check(Ether.Count == 0, "Resynchronising the map clears vents and canisters");

            Receive("WORLD_READY"); Receive("WELCOME 8 1 PILOT 200");
            Receive("UNIT 200 701 8 -4 0 1"); Receive("HP 701 300 300");
            Receive("ETHER 50 0 0.00 0.00 50 0");
            await Flush();
            before = _commands.Count;
            RightClickAt(Ether[50].GlobalPosition + Vector3.Up * .3f);
            await Flush();
            Check(!_commands.Skip(before).Any(c => c.StartsWith("GATHER")), "A pilot cannot fill ether canisters");
            GD.Print("PASS: ether vents and canisters follow ETHER/ETHER_REMOVE; crews right-click to GATHER; pilots cannot");
            GetTree().Quit(0);
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            GetTree().Quit(1);
        }
    }

    private static void CheckSnapshots()
    {
        Check(EtherSnapshot.TryParse("ETHER 5 0 -11.00 -18.00 50 900".Split(' '), out var vent) && !vent.Canister &&
            vent.Position == new Vector3(-11, 0, -18) && vent.HasGas && vent.Warned(899) && !vent.Warned(900) &&
            vent.SecondsUntilEruption(870) == 1, "Vent snapshots carry gas and the announced eruption");
        foreach (string bad in new[] { "ETHER", "ETHER 0 0 0 0 0 0", "ETHER 5 2 0 0 0 0", "ETHER 5 0 NaN 0 0 0",
            "ETHER 5 0 0 0 -1 0", "ETHER 5 1 0 0 0 0", "ETHER 5 1 0 0 10 5", "ETHER 5 0 0 0 0 0 extra" })
            Check(!EtherSnapshot.TryParse(bad.Split(' '), out _), $"Malformed ether line accepted: {bad}");
    }

    private Unit UnitOf(uint id) => Units.TryGetUnit(id, out Unit unit) ? unit : throw new InvalidOperationException($"unit {id} missing");

    private void RightClickAt(Vector3 world)
    {
        Vector2 point = Units.Camera.UnprojectPosition(world);
        using var motion = new InputEventMouseMotion { Position = point, GlobalPosition = point };
        GetViewport().PushInput(motion, true);
        using var input = new InputEventMouseButton
        {
            Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Right,
            Pressed = true, ButtonMask = MouseButtonMask.Right
        };
        GetViewport().PushInput(input, true);
        input.Pressed = false;
        input.ButtonMask = 0;
        GetViewport().PushInput(input, true);
    }

    private void Receive(string message) => ServerLines.Receive(this, message);
    private void InvokeMain(string name, params object[] args) => typeof(Main).GetMethod(name, Private).Invoke(this, args);
    private async Task Flush()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
