using Godot;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

// Team signals through the real input and message paths; only the network is replaced by memory.
public partial class SignalChecks : Main
{
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private MemoryStream _wire;
    private int _read;

    public override async void _Ready()
    {
        try
        {
            CheckWire();
            var net = GetNode<NetClient>("/root/Net");
            _wire = new MemoryStream();
            using var writer = new StreamWriter(_wire, new UTF8Encoding(false)) { AutoFlush = true };
            typeof(NetClient).GetField("_writer", Private).SetValue(net, writer);
            typeof(Main).GetField("_net", Private).SetValue(this, net);
            Invoke("ConnectInput");
            Fog.Configure(Map);
            Receive($"MAP 3 {Map.MapHash}");
            Receive("WORLD_READY");
            Receive("WELCOME 7 1 COMMANDER");
            Receive("SIGHT BUILDING 0 12");
            Receive("BUILDING 0 201 1 -10 0 0");
            Receive("UNIT 0 101 7 -4 5 1");
            Receive("UNIT 0 301 9 8 -6 2");
            Units.Camera.Size = 45;
            CameraNavigation.FocusGround(Units.Camera, Vector3.Zero);
            await Flush();
            Check(Units.TryGetUnit(301, out Unit enemy), "Scene has an enemy unit");
            Check(Buildings.TryGetBuilding(201, out Building hall), "Scene has our hall");

            // Alt+click picks the kind from what is under the cursor and sends the target ID.
            await AltClick(enemy.GlobalPosition + Vector3.Up);
            string attack = (await Sent()).SingleOrDefault();
            Check(attack?.StartsWith("SIGNAL ATTACK ") == true && attack.EndsWith(" 301"), $"Alt+click on an enemy asks to attack it: {attack}");
            CameraNavigation.FocusGround(Units.Camera, hall.GlobalPosition); // Off the bottom HUD in rendered runs.
            await AltClick(hall.GlobalPosition + Vector3.Up * 2);
            CameraNavigation.FocusGround(Units.Camera, Vector3.Zero);
            string going = (await Sent()).SingleOrDefault();
            Check(going?.StartsWith("SIGNAL GOING ") == true && going.EndsWith(" 201"), $"Alt+click on our building says going there: {going}");
            await AltClick(new Vector3(0, 0, -12));
            string danger = (await Sent()).SingleOrDefault();
            Check(danger?.StartsWith("SIGNAL DANGER ") == true && danger.Split(' ').Length == 4, $"Alt+click on open ground warns without a target: {danger}");
            Check(Signals.Active.Count == 0, "Nothing is shown before the server relays the signal");

            // The G wheel picks by direction; a commander cannot ask for a crate.
            await Wheel(new Vector3(0, 0, -12), Vector2.Up * 50);
            Check((await Sent()).SingleOrDefault()?.StartsWith("SIGNAL ATTACK ") == true, "Dragging the wheel up sends attack");
            Check(!GetNode<PlayerInput>("PlayerInput").IsSignalWheelOpen, "Releasing closes the wheel");
            await Wheel(new Vector3(0, 0, -12), Vector2.Down * 50);
            Check((await Sent()).Length == 0, "A commander's crate request is not sent");

            // Server relay: shown with the sender's name, malformed lines ignored, cleared by a new role.
            Receive("SIGNAL 7 GOING 3.5 -2 0");
            Check(Signals.Active.Count == 1 && Signals.Active[0].Signal.Position == new Vector3(3.5f, 0, -2) &&
                Signals.FeedText.Single().EndsWith(TeamSignalKinds.Label(TeamSignalKind.Going)), "A relayed signal is shown with its kind");
            foreach (string invalid in new[] { "SIGNAL 7 HELLO 1 2 0", "SIGNAL 0 ATTACK 1 2 0", "SIGNAL 7 ATTACK NaN 2 0", "SIGNAL 7 ATTACK 1 2", "SIGNAL 7 ATTACK 1 2 0 9" })
                Receive(invalid);
            Check(Signals.Active.Count == 1, "Malformed signals are ignored");
            Receive("WELCOME 7 1 PILOT 200");
            Check(Signals.Active.Count == 0, "A new role starts without old signals");

            // A pilot may ask for a crate.
            await Wheel(new Vector3(0, 0, -12), Vector2.Down * 50);
            Check((await Sent()).SingleOrDefault()?.StartsWith("SIGNAL CRATE ") == true, "A hero's crate request is sent");

            // Spectators only watch.
            Receive("WELCOME 7 0 SPECTATOR");
            await AltClick(new Vector3(0, 0, -12));
            Check((await Sent()).Length == 0, "A spectator cannot send signals");
            Receive("SIGNAL 3 DANGER 1 1 0");
            Check(Signals.Active.Count == 1, "A spectator sees relayed signals");

            GD.Print("PASS: team signals from Alt+click and the G wheel, context kinds, crate role rule, relay display, malformed lines, reset and spectators");
            GetTree().Quit();
        }
        catch (Exception error) { GD.PushError(error.ToString()); GetTree().Quit(1); }
    }

    private static void CheckWire()
    {
        Check(Protocol.BuildSignal(TeamSignalKind.Danger, 1.5f, -2, 0) == "SIGNAL DANGER 1.5 -2", "Signal without a target");
        Check(Protocol.BuildSignal(TeamSignalKind.Attack, 1, 2, 301) == "SIGNAL ATTACK 1 2 301", "Signal with a target");
        foreach (TeamSignalKind kind in Enum.GetValues<TeamSignalKind>())
            Check(TeamSignalKinds.TryParse(TeamSignalKinds.Wire(kind), out var back) && back == kind, "Kind round-trips");
        Check(TeamSignals.WheelChoice(Vector2.One) == null, "The wheel centre chooses by context");
    }

    private async Task AltClick(Vector3 position)
    {
        Vector2 screen = Units.Camera.UnprojectPosition(position);
        foreach (bool pressed in new[] { true, false })
        {
            using var input = new InputEventMouseButton
            {
                Position = screen, GlobalPosition = screen, ButtonIndex = MouseButton.Left, AltPressed = true,
                Pressed = pressed, ButtonMask = pressed ? MouseButtonMask.Left : 0
            };
            GetViewport().PushInput(input, true);
        }
        await Flush();
    }

    private async Task Wheel(Vector3 position, Vector2 drag)
    {
        Vector2 screen = Units.Camera.UnprojectPosition(position);
        Key(true);
        using (var press = new InputEventMouseButton { Position = screen, GlobalPosition = screen, ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left })
            GetViewport().PushInput(press, true);
        Check(GetNode<PlayerInput>("PlayerInput").IsSignalWheelOpen, "Holding G and pressing opens the wheel");
        using (var motion = new InputEventMouseMotion { Position = screen + drag, GlobalPosition = screen + drag, ButtonMask = MouseButtonMask.Left })
            GetViewport().PushInput(motion, true);
        using (var release = new InputEventMouseButton { Position = screen + drag, GlobalPosition = screen + drag, ButtonIndex = MouseButton.Left, Pressed = false })
            GetViewport().PushInput(release, true);
        Key(false);
        await Flush();
    }

    private static void Key(bool pressed)
    {
        using var key = new InputEventKey { Keycode = Godot.Key.G, PhysicalKeycode = Godot.Key.G, Pressed = pressed };
        Input.ParseInputEvent(key);
        Input.FlushBufferedEvents();
    }

    // SIGNAL lines written since the last call. Writes are asynchronous, so wait a few frames.
    private async Task<string[]> Sent()
    {
        for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        string text = Encoding.UTF8.GetString(_wire.ToArray());
        string fresh = text[_read..];
        _read = text.Length;
        return fresh.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(line => line.StartsWith("SIGNAL ")).ToArray();
    }

    private async Task Flush()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private void Receive(string message) => ServerLines.Receive(this, message);
    private void Invoke(string name, params object[] args) => typeof(Main).GetMethod(name, Private).Invoke(this, args);
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
