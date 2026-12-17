using Godot;
using System;
using System.Linq;
using System.Reflection;

// Visual fixture for the commander's HUD using the real Main scene and server messages; this is not a live match.
// --capture saves the headquarters (idle and busy), research lab, squad, production pages, minion, signal/alert, placement and zone-tool views to .godot/commander-hud-*.png.
public partial class CommanderHud : Main
{
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    public override async void _Ready()
    {
        try
        {
            typeof(Main).GetField("_net", Private).SetValue(this, GetNode<NetClient>("/root/Net"));
            Invoke("ConnectInput");
            Fog.Configure(Map);
            Receive($"MAP 2 {Map.MapHash}"); Receive("WORLD_READY"); Receive("WELCOME 7 1 COMMANDER");
            foreach (string sight in new[] { "SIGHT UNIT 0 8", "SIGHT UNIT 1 8", "SIGHT UNIT 2 8", "SIGHT BUILDING 0 12" }) Receive(sight);
            Receive("BUILDING 0 301 1 0 0 0"); Receive("HP 301 2100 2800");
            Receive("UNIT 0 401 7 -5 4 1"); Receive("UNIT 0 402 7 -6 5 1");
            Receive("UNIT 1 403 7 4 4 1"); Receive("UNIT 1 404 7 5 5 1"); Receive("UNIT 2 405 7 4 6 1");
            foreach (uint id in new uint[] { 401, 402, 403, 404, 405 }) Receive($"HP {id} {(id == 404 ? 40 : 90)} 100");
            Receive("STOCK 0 480"); Receive("STOCK 2 120"); Receive("STOCK 4 150");
            Receive("TEAM_LEVEL 1 4"); Receive("TEAM_LEVEL 2 5"); Receive("TEAM_EXP 1 4 260 400 98000"); Receive("TICK 5400");
            Units.Camera.Size = 30;
            CameraNavigation.FocusGround(Units.Camera, new Vector3(0, 0, 3));
            Buildings.TryGetBuilding(301, out Building hall);
            Invoke("SelectBuilding", hall);
            await Capture("hq");
            // A busy headquarters (attack stats plus a full worker queue) and a researching lab are the
            // tallest single selections; both must fit inside the low bottom panel.
            Receive("STATS 301 120 8 1.4 0 12 0"); Receive("QUEUE 301 48 800:0:7:1 801:0:7:1 802:0:7:0 803:0:7:0 804:0:7:0");
            await Capture("hq-busy");
            Receive("BUILDING 9 9600 1 -14 14 0"); Receive("HP 9600 900 1200");
            Receive("KNIGHT_RESEARCH 1 0 9600 4.5 13.5 37 11 13.5 7.25 3.5 8.5");
            Buildings.TryGetBuilding(9600, out Building lab);
            Invoke("ClearSelection");
            Invoke("SelectBuilding", lab);
            await Capture("lab");
            Invoke("ClearSelection");
            foreach (uint id in new uint[] { 403, 404, 405 }) Invoke("SelectUnit", Units.LiveUnits.Single(unit => unit.UnitId == id));
            Invoke("HandleControlGroup", 1, true, false); // Ctrl+1: the group bar above the details.
            await Capture("squad");
            Invoke("ClearSelection");
            Commands.SetProductionPage(CommandPanel.ProductionPage.Upgrades);
            await Capture("pages");
            foreach (string message in new[] {
                "MINION_RULES 12 30", "MINION_XP_RULE 6 5", "MINION_OPTION 100 0 60 460", "MINION_OPTION 101 0 80 480",
                "MINION_OPTION 102 0 140 540", "MINION_LANE 0 0 7 100 100 100 102 101 101 101",
                "MINION_LANE 1 0 7 100 100 100 102 101 101 101", "MINION_WAVE 5700" }) Receive(message);
            GetNode<MinionPanel>("SelectionUI/MinionPanel").SwitchView(true);
            await Capture("minions");
            // Building placement on the first open spot found: the footprint grid and edge colours.
            // The mouse does not drive it here, so the preview holds still for the capture.
            if (Placement.Begin(BuildingCatalog.Barracks))
            {
                Placement.SetProcess(false);
                CameraNavigation.FocusGround(Units.Camera, new Vector3(-60, 0, -14)); // Team 1's grass meadow.
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Vector2 size = GetViewport().GetVisibleRect().Size;
                for (float y = .2f; y < .6f && !Placement.CanPlace; y += .04f)
                    for (float x = .1f; x < .9f && !Placement.CanPlace; x += .04f)
                        Placement.UpdatePreview(size * new Vector2(x, y));
                await Capture("placement");
                Placement.SetProcess(true);
            }
            Placement.Cancel();
            // Zone tools: the held tool's icon follows the cursor, hovering (gather) and dragging (store, erase).
            CameraNavigation.FocusGround(Units.Camera, new Vector3(-60, 0, -14));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Vector2 screen = GetViewport().GetVisibleRect().Size;
            foreach ((ZoneKind kind, string name, bool drag) in new[] {
                (ZoneKind.Gather, "zone-gather", false), (ZoneKind.Store, "zone-store", true),
                (BuildingPlacement.EraseZones, "zone-erase", true) })
            {
                if (!Placement.BeginZone(kind)) continue;
                Placement.SetProcess(false);
                if (drag) Placement.StartZoneStroke(screen * new Vector2(.3f, .3f));
                Placement.UpdatePreview(screen * new Vector2(.45f, .42f));
                await Capture(name);
                Placement.SetProcess(true);
                Placement.Cancel();
            }
            // Signals and edge alerts next to the HUD: a danger ping under the command grid, a hit under the
            // minimap and one off the bottom-right corner, with the mana-stone banner up at the top.
            GetNode<MinionPanel>("SelectionUI/MinionPanel").SwitchView(false);
            CameraNavigation.FocusGround(Units.Camera, new Vector3(0, 0, 3));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Vector2 view = GetViewport().GetVisibleRect().Size;
            Receive("TRIBUTE 1 WAITING 0 0 9000 0 0 0 0 0 0");
            Vector3 underGrid = Ground(view * new Vector2(.9f, .86f)), open = Ground(view * new Vector2(.42f, .42f));
            Receive($"SIGNAL 7 DANGER {underGrid.X:0.##} {underGrid.Z:0.##} 0");
            Receive($"SIGNAL 7 ATTACK {open.X:0.##} {open.Z:0.##} 0");
            Signals.Add(new SignalSnapshot(0, TeamSignalKind.Danger, open + new Vector3(4, 0, 2), 0), Lang.T("자원 더미"));
            Alerts.Notify(9001, Ground(view * new Vector2(.1f, .86f)), building: true);
            Alerts.Notify(9002, Ground(view * new Vector2(1.3f, 1.3f)), building: false);
            await Capture("signals");
            if (OS.GetCmdlineUserArgs().Contains("--capture")) GetTree().Quit();
        }
        catch (Exception error) { GD.PushError(error.ToString()); GetTree().Quit(1); }
    }

    private async System.Threading.Tasks.Task Capture(string name)
    {
        for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!OS.GetCmdlineUserArgs().Contains("--capture")) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var picture = GetViewport().GetTexture().GetImage();
        if (picture.SavePng($"res://.godot/commander-hud-{name}.png") != Error.Ok) throw new Exception("Commander HUD capture failed");
        GD.Print($"PASS: commander HUD {name} captured (fixture messages)");
    }

    // The ground point under a screen point (y = 0), for placing fixture signals and alerts on screen.
    private Vector3 Ground(Vector2 screen)
    {
        Vector3 origin = Units.Camera.ProjectRayOrigin(screen), normal = Units.Camera.ProjectRayNormal(screen);
        return origin + normal * (-origin.Y / normal.Y);
    }

    private void Invoke(string method, params object[] arguments) => typeof(Main).GetMethod(method, Private).Invoke(this, arguments);
    private void Receive(string message) => Invoke("OnMessage", message);
}
