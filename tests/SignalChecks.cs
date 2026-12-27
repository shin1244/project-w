using Godot;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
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
            typeof(NetClient).GetField("_stream", Private).SetValue(net, _wire);
            typeof(Main).GetField("_net", Private).SetValue(this, net);
            Invoke("ConnectInput");
            Fog.Configure(Map);
            Receive($"MAP 4 {Map.MapHash}");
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
            foreach (string invalid in new[] { "SIGNAL 0 ATTACK 1 2 0", "SIGNAL 7 ATTACK NaN 2 0" })
                Receive(invalid);
            Check(Signals.Active.Count == 1, "Malformed signals are ignored");
            Receive("WELCOME 7 1 PILOT 200");
            Check(Signals.Active.Count == 0, "A new role starts without old signals");

            await CheckAlertSounds();

            // A pilot may ask for a crate.
            await Wheel(new Vector3(0, 0, -12), Vector2.Down * 50);
            Check((await Sent()).SingleOrDefault()?.StartsWith("SIGNAL CRATE ") == true, "A hero's crate request is sent");

            // Spectators only watch.
            Receive("WELCOME 7 0 SPECTATOR");
            await AltClick(new Vector3(0, 0, -12));
            Check((await Sent()).Length == 0, "A spectator cannot send signals");
            Receive("SIGNAL 3 DANGER 1 1 0");
            Check(Signals.Active.Count == 1, "A spectator sees relayed signals");

            GD.Print("PASS: team signals from Alt+click and the G wheel, context kinds, crate role rule, relay display, malformed lines, reset and spectators, and the sounds of attacks, signals, refusals and finished upgrades");
            GetTree().Quit();
        }
        catch (Exception error) { GD.PushError(error.ToString()); GetTree().Quit(1); }
    }

    private static void CheckWire()
    {
        Check(ServerLines.Text(Protocol.BuildSignal(TeamSignalKind.Danger, 1.5f, -2, 0)) == "SIGNAL DANGER 1.5 -2", "Signal without a target");
        Check(ServerLines.Text(Protocol.BuildSignal(TeamSignalKind.Attack, 1, 2, 301)) == "SIGNAL ATTACK 1 2 301", "Signal with a target");
        foreach (TeamSignalKind kind in Enum.GetValues<TeamSignalKind>())
            Check(ServerLines.Text(Protocol.BuildSignal(kind, 1, 2, 0)) == $"SIGNAL {kind.ToString().ToUpperInvariant()} 1 2", $"{kind} has the server's word");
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
        string text = ServerLines.Sent(_wire);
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

    // Which news each role hears, from real server messages. The clock is stepped so that waiting
    // alerts start at once.
    private async Task CheckAlertSounds()
    {
        var heard = new System.Collections.Generic.List<string>();
        void Hear(string name, float volume) => heard.Add(name);
        ulong now = Time.GetTicksMsec() + 100_000;
        async Task<string> After(params string[] messages)
        {
            Sfx.ClockOverride = now += AttackNews.Over / 2; // What sounded before has ended, but an attack is still the same one.
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            heard.Clear();
            foreach (string message in messages) Receive(message);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            return string.Join(",", heard);
        }
        Sfx.Instance.Played += Hear;
        try
        {
            CameraNavigation.FocusGround(Units.Camera, Vector3.Zero);
            Receive("WELCOME 7 1 COMMANDER");
            Receive("SIGHT BUILDING 6 12"); Receive("SIGHT UNIT 200 10");
            Receive("BUILDING 0 210 1 -70 0 0"); // Our HQ and tower, both far off screen.
            Receive("BUILDING 6 211 1 70 0 0");
            Receive("UNIT 200 701 7 -70 30 1");
            string[] full = { "HP 210 900 900", "HP 211 900 900", "HP 701 900 900" };
            Check(await After(full) == "", "The first health values are not an attack");
            Check(await After("HP 210 880 900", "HP 210 860 900") == "base-attack", "The commander hears one alert for an attack on the base");
            Check(await After("HP 210 840 900") == "", "The same attack is not told again");
            Check(await After("HP 211 880 900") == "base-attack", "An attack on another building is");
            Check(await After("HP 701 880 900") == "", "The commander does not hear every hit on a pilot");
            Check(await After("SIGNAL 7 DANGER 1 1 0") == "ping-danger" && await After("SIGNAL 7 GOING 1 1 0") == "ping-going", "A signal sounds by its kind");
            Check(await After("SIGNAL 7 ATTACK NaN 2 0") == "", "A malformed signal is silent");
            Check(await After("ERR \"no\"") == "denied", "A refused request answers with the refusal sound");
            Check(await After("TEAM_TIER 1 1 210 2 7 14 37 11 13") == "" && await After("TEAM_TIER 1 2 210 0 0 0 0 0 0") == "research-done", "The commander hears an HQ upgrade finish");
            Check(await After("TEAM_TIER 2 1 210 2 7 14 37 11 13", "TEAM_TIER 2 2 210 0 0 0 0 0 0") == "", "But not the enemy's");

            Receive("WELCOME 7 1 PILOT 200");
            Receive("UNIT 200 701 7 -70 30 1");
            await After(full);
            Check(await After("HP 211 860 900") == "", "A pilot does not hear a tower being hit");
            Check(await After("HP 210 820 900") == "base-attack", "A pilot hears the HQ under attack");
            Check(await After("HP 701 850 880") == "", "Selling armour lowers health without an attack");
            Check(await After("HP 701 840 880") == "pilot-attack", "A pilot hears their own machine hit off screen");

            Receive("BUILDING 6 212 1 4 0 0"); // On screen.
            Receive("HP 212 900 900");
            Check(await After("REMOVE 212") == "building-fall", "A building in view falls with a crash");
            CameraNavigation.FocusGround(Units.Camera, new Vector3(-10, 0, 0));
            await After();
            Buildings.Clear();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Check(heard.Count == 0, "Losing the connection does not sound like the base falling");
            CameraNavigation.FocusGround(Units.Camera, Vector3.Zero);
        }
        finally { Sfx.Instance.Played -= Hear; Sfx.ClockOverride = null; }
    }

    private void Receive(string message) => ServerLines.Receive(this, message);
    private void Invoke(string name, params object[] args) => typeof(Main).GetMethod(name, Private).Invoke(this, args);
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
