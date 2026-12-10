using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

public partial class BuildingPlacementChecks : Main
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly List<string> _commands = new();
    private PlayerInput _input;
    private MemoryStream _wire;
    private void Invoke(string method, params object[] args) => typeof(Main).GetMethod(method, Private).Invoke(this, args);
    private void Receive(string message) => Invoke("OnMessage", message);
    private Unit Unit(uint id = 101) { Check(Units.TryGetUnit(id, out Unit unit), $"Unit {id} exists"); return unit; }
    private Button Slot(int number) => Commands.GetNode<Button>($"Slots/Slot{number}");
    // With no number this picks the 3x3 coal drill from the tier-two menu (slot 7); numbers pick tier-one slots.
    private void ChooseBuilding(int number = 0)
    {
        int menu = 1;
        if (number == 0)
        {
            Receive($"REQUIRES_TIER BUILDING {BuildingCatalog.CoalDrill} 1");
            (menu, number) = (2, 7);
        }
        if (!Commands.IsBuildMenuOpen) Slot(menu).EmitSignal(BaseButton.SignalName.Pressed);
        Check(Commands.IsBuildMenuOpen, "A selected worker can open the build menu");
        Slot(number).EmitSignal(BaseButton.SignalName.Pressed);
        Check(!Commands.IsBuildMenuOpen && Placement.Active, "Choosing a building returns to the base panel and starts placement");
    }
    private Vector2 Screen(float x, float z) => Units.Camera.UnprojectPosition(new Vector3(x, 0, z));
    private string Issue(float x, float z, float width = 2, float depth = 2) =>
        PlacementRules.Check(Map, Buildings, Units, new Vector3(x, 0, z), new Vector2(width, depth));
    private Vector2 SceneFootprint(uint type)
    {
        Node source = Buildings.SceneFor(type).Instantiate();
        Vector2 size = source.GetMeta("footprint").AsVector2I();
        source.Free();
        return size;
    }

    public override async void _Ready()
    {
        var oldCulture = CultureInfo.CurrentCulture;
        try
        {
            Map.MapPath = "res://tests/fixtures/map-fog-occlusion.json";
            Map.LoadLocalMap();
            Fog.Configure(Map);
            var net = GetNode<NetClient>("/root/Net");
            typeof(Main).GetField("_net", Private).SetValue(this, net);
            using var wire = new MemoryStream();
            _wire = wire;
            using var writer = new StreamWriter(wire, new UTF8Encoding(false)) { AutoFlush = true };
            typeof(NetClient).GetField("_writer", Private).SetValue(net, writer);
            Invoke("ConnectInput");
            Units.CommandRequested += _commands.Add;
            Units.CommandRequested += command => Invoke("SendCommand", command);
            _input = GetNode<PlayerInput>("PlayerInput");
            Placement.SetProcess(false);
            Units.SetProcess(false);
            Units.Camera.Position = new Vector3(-8, 32, 22);
            Units.Camera.LookAt(new Vector3(-8, 0, 0));
            Units.Camera.Size = 32;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            BeginSession();
            Receive("SIGHT UNIT 0 20");
            Receive("UNIT 0 101 7 -12 2 1");
            Receive("UNIT 0 102 7 -12 4 1");
            Receive("UNIT 1 201 7 -14 2 1");
            Invoke("SelectUnit", Unit(201));
            Check(Slot(1).Disabled && !Placement.Begin(BuildingCatalog.Barracks) && !Placement.Begin(BuildingCatalog.CoalDrill), "Combat units cannot start construction");
            Invoke("SelectUnit", Unit());
            Units.ToggleSelection(Unit(102));
            Units.ToggleSelection(Unit(201));
            Check(((CommandSlot)Slot(1)).Caption == Lang.T("1티어 건설") + "(Z)" && ((CommandSlot)Slot(2)).Caption == Lang.T("2티어 건설") + "(X)" &&
                !Slot(1).Disabled && !Slot(2).Disabled && Slot(7).Disabled && Slot(8).Disabled && Slot(9).Disabled,
                "Mixed selection with own workers exposes the two tier menus instead of direct build buttons");
            ChooseBuilding();
            Placement.UpdatePreview(Screen(-10.5f, -3.5f));
            Check(Placement.Active && Placement.CanPlace && Placement.PlacementPosition == new Vector3(-10.5f, 0, -3.5f),
                "The coal drill preview follows the cursor's ground center and snaps to the map grid");
            Receive("REQUIRES BUILDING 10 5");
            Check(!Placement.Begin(BuildingCatalog.CoalDrill) && !Units.RequestBuild(BuildingCatalog.CoalDrill, new Vector3(-10.5f, 0, -3.5f), 101),
                "Missing prerequisites block both direct placement and command requests");
            Receive("BUILDING 5 900 1 8 12 0");
            Check(Placement.Begin(BuildingCatalog.CoalDrill), "Completed prerequisites allow placement");
            Receive("REMOVE 900");
            Check(!Placement.TryPlace(Screen(-10.5f, -3.5f)) && Placement.Active &&
                Placement.BlockReason.Contains(Lang.T("비허가 실험실")) && _commands.Count == 0,
                "Losing prerequisites during placement blocks the click without sending BUILD");
            Receive("REQUIRES BUILDING 10");
            Placement.UpdatePreview(Screen(-10.5f, -3.5f));
            Check(Placement.CanPlace, "Placement recovers when the live requirements are satisfied again");
            var ghost = Placement.GetNode<PlacementPreviewImage>("PreviewCanvas/BuildPreview");
            foreach (uint type in new[] { BuildingCatalog.Barracks, BuildingCatalog.Forge, BuildingCatalog.Workshop })
                Check(ghost.Select(type, out Vector2 size) && size == SceneFootprint(type),
                    "Cached construction previews and live scenes use the same footprint");
            ghost.Select(BuildingCatalog.CoalDrill, out _);
            Check(Issue(-20, 0)?.Contains(Lang.T("맵 밖에는 지을 수 없습니다.")) == true, "Entire footprint must fit inside the map");
            Check(Issue(1, -8)?.Contains(Lang.T("벽이나 나무가 있는 곳에는 지을 수 없습니다.")) == true, "Walls block construction");
            Check(Issue(1, 0)?.Contains(Lang.T("벽이나 나무가 있는 곳에는 지을 수 없습니다.")) == true, "A two-cell tree blocks its whole footprint");
            Receive("TREE 581 0");
            Check(Issue(1, 0) == null, "Server-confirmed tree removal opens its footprint");
            Check(Issue(-12, 2)?.Contains(Lang.T("유닛이 있는 곳에는 지을 수 없습니다.")) == true, "The builder itself also occupies ground");
            Receive("BUILDING 10 501 1 -10.5 -3.5 0");
            Receive("HP 501 150 200");
            long before = _wire.Length;
            Click(-10.5f, -3.5f);
            Check(_wire.Length == before && Placement.Active && !Placement.CanPlace && Placement.Status.Text.Contains(Lang.T("다른 건물과 겹칩니다.")),
                "Blocked click shows a reason, stays in placement mode and sends nothing");
            Receive("REMOVE 501");
            Receive("UNIT 100 303 0 10 5 2");
            Receive("TICK 100");
            Receive("POS 303 -10.5 -3.5");
            Check(Unit(303).GlobalPosition == new Vector3(10, 0, 5) && Issue(-10.5f, -3.5f)?.Contains(Lang.T("유닛이 있는 곳에는 지을 수 없습니다.")) == true,
                "Occupancy uses the latest received position instead of the delayed render position");
            Receive("HIDE 303");
            Placement.UpdatePreview(Screen(-10.5f, -3.5f));
            Check(Placement.CanPlace, "Hidden/removed units no longer occupy the client's known world");
            before = _wire.Length;
            Click(-10.5f, -3.5f);
            Check(!Placement.Active && _commands.Count == 1 && _commands[0] == "BUILD 10 -10.5 -3.5 101", "One click sends one request using one deterministic selected worker");
            Check(Encoding.UTF8.GetString(_wire.ToArray().AsSpan((int)before)) == "BUILD 10 -10.5 -3.5 101" + System.Environment.NewLine,
                "Main and NetClient write the exact requested BUILD wire format");
            Check(Buildings.LiveBuildings.Count == 0 && Units.SelectedUnitIds.Count == 3, "Request creates no speculative building and preserves selection");

            Receive("BUILDING 10 502 1 -10.5 -3.5 0");
            Check(Buildings.TryGetBuilding(502, out Building drill) && drill.BuildingType == BuildingCatalog.CoalDrill, "A server BUILDING response creates the coal drill");
            Invoke("SelectBuilding", drill);
            var details = GetNode<SelectionDetails>("SelectionUI/SelectionDetails");
            var title = (Label)typeof(SelectionDetails).GetField("_title", Private).GetValue(details);
            Check(title.Text == Lang.T("석탄 시추기"), "New building selection uses its correct name");
            Invoke("SelectUnit", Unit());
            ChooseBuilding(4);
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Vector2 barracksSize = SceneFootprint(BuildingCatalog.Barracks);
            Vector2 barracksCenter = new Vector2(-8, -5) + barracksSize * .5f;
            Click(barracksCenter.X, barracksCenter.Y);
            string barracksCommand = FormattableString.Invariant($"BUILD 4 {barracksCenter.X} {barracksCenter.Y} 101");
            Check(_commands.Count == 2 && _commands[1] == barracksCommand, "Barracks aligns its scene footprint and writes invariant coordinates");
            Receive("BUILDING 4 503 1 8 -4 0");
            Check(Buildings.TryGetBuilding(503, out Building barracks) && barracks.BuildingType == BuildingCatalog.Barracks, "Server responses support both new building types");
            float besideBarracks = barracks.GlobalPosition.Z + barracksSize.Y * .5f + .6f;
            Check(Issue(8, besideBarracks, 1, 1) == null, "Ground beyond the building footprint stays available");
            Receive("BUILDING 4 503 1 8 -4 1.5707963");
            Check(Issue(8, besideBarracks, 1, 1) == null, "Server yaw and visual facing do not rotate the server-aligned footprint");
            Check(Issue(-8, -3.5f) == null && Issue(-8.1f, -3.5f)?.Contains(Lang.T("다른 건물과 겹칩니다.")) == true, "Touching edges are allowed while partial footprint overlap is blocked");

            // The branch (type 2) was removed (2026-12-10); its number stays unused like the quarters (3).
            foreach (uint unavailable in new[] { BuildingCatalog.TownHall, BuildingCatalog.Fortress, BuildingCatalog.Store, BuildingCatalog.Supply })
                Check(!Placement.Begin(unavailable) && !Units.RequestBuild(unavailable, new Vector3(-4, 0, -8), 101),
                    $"Type {unavailable} is unavailable for player construction in both preview and command paths");
            ChooseBuilding(5);
            Vector2 forgeSize = SceneFootprint(BuildingCatalog.Forge);
            Vector2 forgeCenter = new Vector2(-8, -5) + forgeSize * .5f;
            Placement.UpdatePreview(Screen(forgeCenter.X, forgeCenter.Y));
            Check(Placement.Active && Placement.CanPlace && Placement.Status.Text.Contains(Lang.F("{0} 배치 · 좌클릭: 건설", Lang.T("비허가 실험실"))),
                "Tier-one slot 5 selects the cached forge preview");
            before = _wire.Length;
            int buildingsBefore = Buildings.LiveBuildings.Count;
            Click(forgeCenter.X, forgeCenter.Y);
            string forgeCommand = FormattableString.Invariant($"BUILD 5 {forgeCenter.X} {forgeCenter.Y} 101");
            Check(_commands.Count == 3 && _commands[2] == forgeCommand && !Placement.Active &&
                Encoding.UTF8.GetString(_wire.ToArray().AsSpan((int)before)) == forgeCommand + System.Environment.NewLine &&
                Buildings.LiveBuildings.Count == buildingsBefore, "Forge sends exactly one type 5 BUILD and waits for the server");
            Receive(FormattableString.Invariant($"BUILDING 5 505 1 {forgeCenter.X} {forgeCenter.Y} 0"));
            Check(Buildings.TryGetBuilding(505, out Building forge) && forge.BuildingType == BuildingCatalog.Forge &&
                (Vector2)forge.GetMeta("footprint").AsVector2I() == forgeSize, "Type 5 response uses the scene footprint");
            Invoke("SelectBuilding", forge);
            Check(title.Text == Lang.T("비허가 실험실"), "Forge selection displays its synchronized name");
            Invoke("SelectUnit", Unit());
            ChooseBuilding(10);
            before = _wire.Length;
            Click(-5.1f, 3.1f); // An even 2x2 footprint centres on a cell corner.
            Check(_commands.Count == 4 && _commands[3] == "BUILD 6 -5 3 101" && !Placement.Active &&
                Encoding.UTF8.GetString(_wire.ToArray().AsSpan((int)before)) == "BUILD 6 -5 3 101" + System.Environment.NewLine,
                "Tower uses the R menu entry and sends its 2x2 grid-aligned footprint");
            Receive("BUILDING 6 506 1 6 -8 0");
            Check(Buildings.TryGetBuilding(506, out Building tower) && tower.BuildingType == BuildingCatalog.Tower &&
                tower.GetMeta("footprint").AsVector2I() == new Vector2I(2, 2) && tower.IsDefense,
                "Type 6 response creates the 2x2 watchtower rather than a fortress");
            Invoke("SelectBuilding", tower);
            Check(title.Text == Lang.T("감시탑") + " · " + Lang.F("{0}티어", 1), "Small tower displays its separate name and team tier");
            Check(Issue(6, -8)?.Contains(Lang.T("다른 건물과 겹칩니다.")) == true, "The confirmed tower blocks overlapping construction");
            Invoke("SelectUnit", Unit());

            ChooseBuilding();
            using (var right = new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true }) _input._Input(right);
            _input._PhysicsProcess(0);
            Check(!Placement.Active && _commands.Count == 4, "Right click cancels without leaking a MOVE order");
            ChooseBuilding();
            using (var escape = new InputEventKey { Keycode = Key.Escape, Pressed = true }) _input._Input(escape);
            Check(!Placement.Active, "Escape cancels placement");
            ChooseBuilding();
            GetWindow().EmitSignal(Window.SignalName.FocusExited);
            Check(!Placement.Active, "Losing focus removes the ghost");
            ChooseBuilding();
            using (var attack = new InputEventKey { Keycode = Key.A, Pressed = true }) _input._UnhandledInput(attack);
            Check(!Placement.Active && _input.IsAttackTargeting, "Attack targeting replaces construction cleanly");
            ChooseBuilding();
            Check(!_input.IsAttackTargeting && Placement.Active, "Construction replaces attack targeting cleanly");

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Vector2 buttonPoint = Slot(8).GetGlobalRect().GetCenter();
            using (var motion = new InputEventMouseMotion { Position = buttonPoint, GlobalPosition = buttonPoint })
                GetViewport().PushInput(motion, true);
            Placement.UpdatePreview(buttonPoint);
            Check(!Placement.CanPlace && !ghost.Visible,
                $"UI hover hides the world preview: hovered={GetViewport().GuiGetHoveredControl()}, point={buttonPoint}");
            using (var press = new InputEventMouseButton { Position = buttonPoint, GlobalPosition = buttonPoint, ButtonIndex = MouseButton.Left, Pressed = true })
                GetViewport().PushInput(press, true);
            using (var release = new InputEventMouseButton { Position = buttonPoint, GlobalPosition = buttonPoint, ButtonIndex = MouseButton.Left, Pressed = false })
                GetViewport().PushInput(release, true);
            Check(_commands.Count == 4, "Clicking a UI button never places a building underneath it");
            using (var motion = new InputEventMouseMotion { Position = Screen(-4, -4), GlobalPosition = Screen(-4, -4) })
                GetViewport().PushInput(motion, true);

            Invoke("SelectUnit", Unit(201));
            Check(!Placement.Active && Slot(1).Disabled, "Changing to a combat-only selection cancels placement");
            Invoke("SelectUnit", Unit());
            ChooseBuilding();
            Receive("REMOVE 101");
            Check(!Placement.Active, "Losing the selected worker cancels placement");
            Invoke("SelectUnit", Unit(102));
            ChooseBuilding();
            Map.StopSync();
            Check(!Placement.TryPlace(Screen(-4, -4)) && _commands.Count == 4, "Unsynchronized worlds cannot send construction requests");
            BeginSession();
            Receive("UNIT 0 101 7 -12 2 1");
            Invoke("SelectUnit", Unit());
            ChooseBuilding();
            Receive($"MAP 2 {Map.MapHash}");
            Check(!Placement.Active, "Map resynchronization clears placement and stale worker identity");
            Receive("WORLD_READY"); Receive("WELCOME 7 1 COMMANDER"); Receive("UNIT 0 101 7 -12 2 1");
            Invoke("SelectUnit", Unit());
            ChooseBuilding();
            Invoke("OnConnectionClosed", "Placement test disconnect");
            Check(!Placement.Active && Units.LiveUnits.Count == 0, "Disconnect cleans the ghost and selected worker");
            CheckRoad();
            CheckZone();
            CheckZoneTrees();
            CheckJobs();
            CheckOilDerrick();
            GD.Print("PASS: worker construction menu, commander work board (worker-less BUILD/ROAD, JOB ghosts and planned roads, job cancel tool), terrain/tree/unit/server-aligned building occupancy, oilfield-only derrick snapping/occupancy/removal, exact BUILD framing, server-only creation, cancel/UI/sync/reconnect gates");
            GetTree().Quit();
        }
        catch (Exception error) { GD.PushError(error.ToString()); GetTree().Quit(1); }
        finally { CultureInfo.CurrentCulture = oldCulture; }
    }

    private void BeginSession()
    {
        Receive($"MAP 2 {Map.MapHash}"); Receive("WORLD_READY"); Receive("WELCOME 7 1 COMMANDER");
    }

    private static Vector2I TestPiece(MapWorld map, float x, float z, int cells) => new(
        Mathf.FloorToInt(Mathf.FloorToInt((x - map.GridOrigin.X) / map.CellSize) / (float)cells) * cells,
        Mathf.FloorToInt(Mathf.FloorToInt((z - map.GridOrigin.Y) / map.CellSize) / (float)cells) * cells);

    private void CheckRoad()
    {
        Map.MapPath = "res://tests/fixtures/map-fog-occlusion.json";
        Map.LoadLocalMap();
        Fog.Configure(Map);
        BeginSession();
        Receive("UNIT 0 101 7 -12 2 1");
        Invoke("SelectUnit", Unit());
        Units.Camera.Position = new Vector3(-8, 32, 22);
        Units.Camera.LookAt(new Vector3(-8, 0, 0));
        Units.Camera.Size = 32;
        Check(!Placement.BeginRoad() && !Placement.Active, "Road placement waits for the server's ROAD_DEF");
        Receive("ROAD_DEF 10 0 2 2 15 4");
        Receive("STOCK 0 1000");

        // Edge-connected pieces on the piece grid, never more than the server allows.
        var line = BuildingPlacement.RoadLine(new Vector2I(0, 0), new Vector2I(6, 2), 2, 10);
        bool connected = true;
        for (int i = 1; i < line.Count; i++)
            connected &= Mathf.Abs(line[i].X - line[i - 1].X) + Mathf.Abs(line[i].Y - line[i - 1].Y) == 2;
        Check(connected && line.Count == 5 && line[0] == new Vector2I(0, 0) && line[^1] == new Vector2I(6, 2),
            "A road line joins its ends through pieces that share an edge");
        Check(BuildingPlacement.RoadLine(new Vector2I(0, 0), new Vector2I(40, 0), 2, 4).Count == 4, "A road line stops at the most pieces per command");

        Check(Placement.BeginRoad() && Placement.PlacingRoad, "A selected worker starts road placement");
        int before = _commands.Count;
        Placement.StartRoadStroke(Screen(-18.5f, 8.5f));
        Check(Placement.TryPlace(Screen(-13.5f, 8.5f)) && !Placement.Active && _commands.Count == before + 1,
            $"Press, drag and release sends one ROAD and ends placement: {Placement.BlockReason}");
        Vector2I a = TestPiece(Map, -18.5f, 8.5f, 2), b = TestPiece(Map, -13.5f, 8.5f, 2);
        var pieces = BuildingPlacement.RoadLine(a, b, 2, 4);
        Check(_commands[^1] == "ROAD 101 " + string.Join(" ", pieces.Select(p => $"{p.X} {p.Y}")),
            $"ROAD lists the dragged pieces in order: {_commands[^1]}");

        Receive($"ROAD {a.X} {a.Y} 2");
        Check(Map.IsRoad(a.X, a.Y) && Map.IsRoad(a.X + 1, a.Y + 1) && !Map.IsRoad(a.X + 2, a.Y),
            "ROAD trims its cells x cells from the lower-left cell");
        Vector2 paved = Map.GridOrigin + (Vector2)a * Map.CellSize + Vector2.One * Map.CellSize;
        Check(Issue(paved.X, paved.Y)?.Contains(Lang.T("도로에는 건물을 지을 수 없습니다.")) != true && !Map.IsMapRoad(a.X, a.Y),
            "Trimmed ground is fast but open ground: buildings may go on it, unlike map roads");
        Check(Placement.BeginRoad(), "Road placement starts again");
        before = _commands.Count;
        Placement.StartRoadStroke(Screen(-18.5f, 8.5f));
        Placement.TryPlace(Screen(-15.5f, 8.5f));
        Check(_commands.Count == before + 1 && !_commands[^1].Contains($" {a.X} {a.Y} ") && _commands[^1].StartsWith("ROAD 101 "),
            $"Pieces that are already road are left out: {_commands[^1]}");

        Check(Placement.BeginRoad(), "Road placement starts for the blocked case");
        before = _commands.Count;
        Placement.StartRoadStroke(Screen(0.5f, 8.5f)); // The wall column.
        Check(!Placement.TryPlace(Screen(0.5f, 8.5f)) && _commands.Count == before &&
            Placement.BlockReason.Contains(Lang.T("벽이나 나무가 있는 곳에는 지을 수 없습니다.")),
            "A stroke with only blocked pieces sends nothing and says why");
        Placement.Cancel();

        Check(!Map.ApplyRoad("ROAD 1 2 0".Split(' ')) && !Map.IsSynchronized, "A malformed ROAD stops the map sync");
        BeginSession();
        Check(!Map.IsRoad(a.X, a.Y), "A new map synchronization starts from the map file's roads");
    }

    // F4 구역 지우기: 끈 사각형 안에 있는 종류만 해제 명령을 보내고, 지울 구역이 없으면 아무것도 보내지 않습니다.
    // 이때 a 칸은 저장 구역입니다.
    private void CheckZoneEraser(Vector2I a)
    {
        Receive($"LOG_ZONE_ROW {a.Y} {a.X + 1} 1");
        Check(Placement.BeginZone(BuildingPlacement.EraseZones) && Placement.PlacingZone && Placement.ZoneTool == BuildingPlacement.EraseZones,
            "F4 picks up the zone eraser");
        int before = _commands.Count;
        Placement.StartZoneStroke(Screen(-18.5f, 8.5f));
        Check(Placement.ZoneStrokeRemoves && Placement.TryPlace(Screen(-17.5f, 8.5f)) && Placement.PlacingZone && _commands.Count == before + 2 &&
            _commands[^2] == $"LOG_ZONE 0 {a.X} {a.Y} {a.X + 1} {a.Y}" && _commands[^1] == $"STORE_ZONE 0 {a.X} {a.Y} {a.X + 1} {a.Y}",
            $"The eraser clears every kind inside the rectangle and nothing else: {string.Join(" | ", _commands.Skip(before))}");
        Receive($"LOG_ZONE_ROW {a.Y}");
        Receive($"STORE_ZONE_ROW {a.Y}");
        before = _commands.Count;
        Placement.StartZoneStroke(Screen(-18.5f, 8.5f));
        Check(Placement.TryPlace(Screen(-17.5f, 8.5f)) && Placement.PlacingZone && _commands.Count == before,
            "Erasing where there is no zone sends nothing and keeps the tool");
        Placement.Cancel();
    }

    // 우리 채집·벌목 구역에 한 칸이라도 걸친 나무는 그 구역 색 테두리를 씁니다. 벌목이 채집보다 앞서고, 구역이 빠지면 테두리도 빠집니다.
    // 시험 맵의 나무는 (20, 14)에서 2×2칸을 덮습니다.
    private void CheckZoneTrees()
    {
        BeginSession();
        const int x = 20, z = 14;
        uint id = (uint)(z * Map.GridSize.X + x + 1);
        Check(Map.Resources.TryGetResource(id, out ResourceNode tree) && tree.ZoneOutline == null, "A tree outside every zone has no zone outline");
        Receive($"LOG_ZONE_ROW {z + 1} {x + 1} 1");
        Check(tree.ZoneOutline == MapWorld.GatherTreeOutline && Map.TreeZone(x, z) == ZoneKind.Gather,
            "A tree with one cell in the gathering zone wears the brass outline");
        Check(tree.GetNode("Visual").FindChildren("*", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>()
            .All(mesh => mesh.MaterialOverlay == MapWorld.GatherTreeOutline), "Every part of the tree model gets the outline");
        Receive($"CLEAR_ZONE_ROW {z} {x} 1");
        Check(tree.ZoneOutline == MapWorld.ClearTreeOutline, "Clearing zone over gathering zone: the clearing outline wins");
        Receive($"CLEAR_ZONE_ROW {z}");
        Check(tree.ZoneOutline == MapWorld.GatherTreeOutline, "Leaving the clearing zone falls back to the gathering outline");
        Receive($"STORE_ZONE_ROW {z + 1} {x + 1} 1");
        Check(tree.ZoneOutline == null, "A storage zone puts no outline on the tree");
        Receive($"LOG_ZONE_ROW {z + 1} {x} 1");
        Receive("TREE " + id + " 0");
        Check(!Map.Resources.TryGetResource(id, out _), "The felled tree is gone");
        Receive("TREE " + id + " 5");
        Check(Map.Resources.TryGetResource(id, out ResourceNode regrown) && regrown.ZoneOutline == MapWorld.GatherTreeOutline,
            "A tree that grows back inside the zone gets its outline again");
        BeginSession();
        Check(Map.Resources.TryGetResource(id, out ResourceNode fresh) && fresh.ZoneOutline == null,
            "A new map synchronization starts without zone outlines");
    }

    // Uses the map and camera CheckRoad set up.
    private void CheckZone()
    {
        BeginSession();
        Receive("UNIT 0 101 7 -12 2 1");
        Invoke("SelectUnit", Unit());
        Check(Placement.BeginZone(ZoneKind.Gather) && Placement.PlacingZone, "The commander picks up the gathering zone tool");
        int before = _commands.Count;
        Placement.StartZoneStroke(Screen(-18.5f, 8.5f));
        Check(Placement.TryPlace(Screen(-13.5f, 10.5f)) && Placement.PlacingZone && _commands.Count == before + 1,
            "Press, drag and release sends one LOG_ZONE and keeps the tool for the next stroke");
        Vector2I a = TestPiece(Map, -18.5f, 8.5f, 1), b = TestPiece(Map, -13.5f, 10.5f, 1);
        Check(_commands[^1] == $"LOG_ZONE 1 {a.X} {a.Y} {b.X} {b.Y}", $"LOG_ZONE adds the dragged cell rectangle: {_commands[^1]}");
        Receive($"LOG_ZONE_ROW {a.Y} {a.X} {b.X - a.X + 1}");
        Check(Map.IsLoggingZone(a.X, a.Y) && Map.IsLoggingZone(b.X, a.Y) && !Map.IsLoggingZone(a.X, a.Y + 1) &&
            !Map.IsLoggingZone(b.X + 1, a.Y) && Map.LoggingZoneLayer.IsZone(a), "LOG_ZONE_ROW marks exactly its runs");
        before = _commands.Count;
        Placement.StartZoneStroke(Screen(-18.5f, 8.5f));
        Check(Placement.ZoneStrokeRemoves && Placement.TryPlace(Screen(-18.5f, 8.5f)) && _commands.Count == before + 1 &&
            _commands[^1] == $"LOG_ZONE 0 {a.X} {a.Y} {a.X} {a.Y}", $"A stroke that starts in the zone clears: {_commands[^1]}");
        Receive($"LOG_ZONE_ROW {a.Y}");
        Check(!Map.IsLoggingZone(a.X, a.Y) && !Map.IsLoggingZone(b.X, a.Y), "A row without runs has no zone left");
        Placement.Cancel();
        Check(!Placement.Active && !Placement.PlacingZone, "Right-click or Esc puts the zone tool down");

        Receive($"LOG_ZONE_ROW {a.Y} {a.X} 1");
        Check(Placement.BeginZone(ZoneKind.Gather) && Placement.ZoneTool == ZoneKind.Gather, "F2 picks up the gathering zone tool");
        Check(Placement.BeginZone(ZoneKind.Clear) && Placement.PlacingZone && Placement.ZoneTool == ZoneKind.Clear, "F3 switches straight to the clearing zone tool");
        before = _commands.Count;
        Placement.StartZoneStroke(Screen(-18.5f, 8.5f));
        Check(!Placement.ZoneStrokeRemoves && Placement.TryPlace(Screen(-18.5f, 8.5f)) && _commands.Count == before + 1 &&
            _commands[^1] == $"CLEAR_ZONE 1 {a.X} {a.Y} {a.X} {a.Y}", $"A clearing stroke over a gathering cell adds the clearing zone: {_commands[^1]}");
        Receive($"LOG_ZONE_ROW {a.Y}");
        Receive($"CLEAR_ZONE_ROW {a.Y} {a.X} 1");
        Check(Map.ZoneAt(a.X, a.Y) == ZoneKind.Clear && Map.ZoneLayer(ZoneKind.Clear).IsZone(a) && !Map.ZoneLayer(ZoneKind.Gather).IsZone(a) &&
            Map.IsLoggingZone(a.X, a.Y), "CLEAR_ZONE_ROW repaints the cell as clearing zone, where trees are still felled");
        Receive($"LOG_ZONE_ROW {a.Y} {a.X} 1");
        Check(Map.ZoneAt(a.X, a.Y) == ZoneKind.Gather && !Map.ZoneLayer(ZoneKind.Clear).IsZone(a), "A cell holds one zone kind");
        Check(Placement.BeginZone(ZoneKind.Store) && Placement.ZoneTool == ZoneKind.Store, "F1 picks up the storage zone tool");
        before = _commands.Count;
        Placement.StartZoneStroke(Screen(-18.5f, 8.5f));
        Check(Placement.TryPlace(Screen(-18.5f, 8.5f)) && _commands.Count == before + 1 &&
            _commands[^1] == $"STORE_ZONE 1 {a.X} {a.Y} {a.X} {a.Y}", $"A storage stroke sends STORE_ZONE: {_commands[^1]}");
        Receive($"LOG_ZONE_ROW {a.Y}");
        Receive($"STORE_ZONE_ROW {a.Y} {a.X} 1");
        Check(Map.ZoneAt(a.X, a.Y) == ZoneKind.Store && Map.ZoneLayer(ZoneKind.Store).IsZone(a) && !Map.IsLoggingZone(a.X, a.Y),
            "STORE_ZONE_ROW paints storage, where no trees are felled");
        Placement.Cancel();
        CheckZoneEraser(a);

        // 더미: 덮은 칸에는 건물을 놓을 수 없고, 양 0이면 없어집니다.
        Vector3 cellCenter = new(Map.GridOrigin.X + (a.X + 1) * Map.CellSize, 0, Map.GridOrigin.Y + (a.Y + 1) * Map.CellSize);
        Receive($"PILE 900 1 0 {a.X} {a.Y} 2 40 0");
        Check(Map.HasPile(a.X + 1, a.Y + 1) && !Map.HasPile(a.X + 2, a.Y) && Map.Piles.Total(0) == 40 &&
            Map.Piles.TryGet(900, out uint pileType, out int pileAmount, out bool pileLoose) && pileType == 0 && pileAmount == 40 && !pileLoose,
            "PILE places a pile over its cells");
        Check(PlacementRules.Check(Map, Buildings, Units, cellCenter, new Vector2(2, 2)) == Lang.T("자원 더미 위에는 건물을 지을 수 없습니다."),
            "No building over a pile");
        Receive($"PILE 900 1 0 {a.X} {a.Y} 2 0 1");
        Check(!Map.HasPile(a.X + 1, a.Y + 1) && Map.Piles.Count == 0, "A pile with nothing left is removed");
        // 적 더미: 시야 안에서만 오고, 오른쪽 클릭으로 칠 대상이 됩니다. 우리 더미는 대상이 아닙니다.
        Receive($"PILE 902 2 0 {a.X} {a.Y} 2 30 0");
        Receive($"PILE 903 1 0 {a.X + 2} {a.Y} 2 20 0");
        Vector3 ownCenter = cellCenter + new Vector3(2 * Map.CellSize, 0, 0);
        Check(Map.EnemyPileAt(cellCenter, Units.LocalTeam) == 902 && Map.EnemyPileAt(ownCenter, Units.LocalTeam) == 0 &&
            Units.EnemyPileAt?.Invoke(cellCenter) == 902,
            "Right-click finds an enemy pile but never our own");
        Check(Map.Piles.Total(0, Units.LocalTeam) == 20 && Map.Piles.Total(0) == 50, "Pile totals can be counted for one team");
        Receive($"PILE 902 2 0 {a.X} {a.Y} 2 0 0");
        Check(!Map.HasPile(a.X + 1, a.Y + 1) && Map.EnemyPileAt(cellCenter, Units.LocalTeam) == 0,
            "An enemy pile that leaves sight is hidden");
        Receive($"PILE 903 1 0 {a.X + 2} {a.Y} 2 0 0");
        Check(!Map.ApplyPile($"PILE 901 1 0 {Map.GridSize.X - 1} 0 2 10 0".Split(' ')) && !Map.IsSynchronized,
            "A PILE past the map edge stops the map sync");
        BeginSession();
        Check(!Map.ApplyZoneRow($"LOG_ZONE_ROW {a.Y} {Map.GridSize.X - 1} 2".Split(' '), ZoneKind.Gather) && !Map.IsSynchronized,
            "A LOG_ZONE_ROW past the map edge stops the map sync");
        BeginSession();
        Check(!Map.IsLoggingZone(a.X, a.Y), "A new map synchronization waits for the server's zone rows");
    }

    // 작업판: 노동자를 고르지 않은 지휘관의 건설·길 명령, JOB 부지·계획 길 표시, 작업 취소 도구. CheckRoad의 맵과 카메라를 씁니다.
    private void CheckJobs()
    {
        BeginSession();
        Receive("ROAD_DEF 10 0 2 2 15 4");
        Receive("STOCK 0 1000");
        Receive("UNIT 0 101 7 -12 2 1");
        Units.ClearSelection();
        Check(Placement.Begin(BuildingCatalog.Tower), "A commander with nothing selected opens construction for the work board");
        int before = _commands.Count;
        Click(-16f, 10f);
        Check(_commands.Count == before + 1 && _commands[^1] == "BUILD 6 -16 10" && !Placement.Active,
            $"A work board BUILD leaves the worker out for the server to pick: {_commands[^1]}");
        Check(Placement.BeginRoad(), "A commander with nothing selected starts road placement");
        Placement.StartRoadStroke(Screen(-18.5f, 4.5f));
        Placement.TryPlace(Screen(-18.5f, 4.5f));
        Vector2I piece = TestPiece(Map, -18.5f, 4.5f, 2);
        Check(_commands[^1] == $"ROAD {piece.X} {piece.Y}", $"A work board ROAD lists only pieces: {_commands[^1]}");

        Receive("JOB 900 1 2 -16 10 0 0 0 0");
        Receive($"JOB 901 2 0 {piece.X} {piece.Y} 0 0 0 0");
        Check(Buildings.Jobs.Count == 2 && Buildings.HasJobGhost(900) && !Buildings.HasJobGhost(901),
            "A waiting build job shows a ghost site and a road job none");
        Check(Map.RoadOverlayState(piece) == BuiltRoads.RoadState.Planned &&
            Map.RoadOverlayState(piece + Vector2I.One) == BuiltRoads.RoadState.Planned && !Map.IsRoad(piece.X, piece.Y),
            "A road job draws every cell of its piece as planned without paving it");
        Receive("JOB 900 1 2 -16 10 101 0 0 0");
        Check(Buildings.Jobs[900].Worker == 101 && Buildings.HasJobGhost(900), "Assigning a worker updates the same job");
        Receive("JOB 900 1 2 -16 10 0 0 1 0");
        Check(Buildings.Jobs[900].Danger && Buildings.Jobs[900].Worker == 0, "A job whose worker was hit is marked in danger");
        Receive("JOB 900 1 2 -16 10 101 0 0 0");
        Check(!Buildings.Jobs[900].Danger, "The danger mark clears with the next JOB");
        Receive("JOB 902 x");
        Receive("JOB 900 2 0 1 1 0 0 0 0");
        Receive("JOB 903 1 2 -16 10 0 0 0");
        Receive("JOB 904 1 2 -16 10 0 0 2 0");
        Receive("JOB 905 6 0 1 1 0 0 0 0");
        Receive("JOB 906 4 0 1 1 0 0 0 -5");
        Check(Buildings.Jobs.Count == 2 && Buildings.Jobs[900].IsBuild && Map.IsSynchronized,
            "Malformed JOB lines and kind changes are ignored without stopping the map");

        Invoke("SelectUnit", Unit());
        Check(Placement.BeginJobCancel() && Placement.CancellingJobs, "The commander picks up the job cancel tool");
        before = _commands.Count;
        Check(Placement.TryPlace(Screen(-16f, 10f)) && _commands[^1] == "JOB_CANCEL 900" && Placement.CancellingJobs,
            "Clicking an unbuilt site cancels its job and keeps the tool");
        Check(Placement.TryPlace(Screen(-18.5f, 4.5f)) && _commands[^1] == "JOB_CANCEL 901" && _commands.Count == before + 2,
            "Clicking a planned road piece cancels its job");
        Check(!Placement.TryPlace(Screen(-6f, 0f)) && _commands.Count == before + 2, "Clicking where no job is sends nothing");
        Placement.Cancel();
        Check(!Placement.Active && !Placement.CancellingJobs, "Right-click or Esc puts the cancel tool down");

        Receive("JOB 901 0");
        Check(!Buildings.Jobs.ContainsKey(901) && Map.RoadOverlayState(piece) == BuiltRoads.RoadState.None, "A finished road job clears its plan");
        Receive("JOB 900 1 6 -16 10 101 503 0 0");
        Check(!Buildings.HasJobGhost(900), "A placed building drops its ghost for the construction site");

        Receive("WELCOME 7 1 HERO 200");
        Units.ClearSelection();
        Check(!Placement.Begin(BuildingCatalog.Tower) && !Placement.BeginJobCancel() && !Units.RequestGatherIdle() &&
            !Units.RequestBuild(BuildingCatalog.Tower, new Vector3(-16, 0, 10), 0), "Only the commander uses the work board");
        BeginSession();
        Check(Buildings.Jobs.Count == 0 && !Buildings.HasJobGhost(900), "A new map synchronization clears the work board");
    }

    private void CheckOilDerrick()
    {
        Map.MapPath = "res://tests/fixtures/map-oil-derrick.json";
        Map.LoadLocalMap();
        Fog.Configure(Map);
        BeginSession();
        Check(Map.TryGetOilFieldCenter(new Vector3(-1, 0, -7), out Vector3 exactCenter) && exactCenter == new Vector3(-1, 0, -7),
            "An exact oilfield center takes precedence over an earlier overlapping cursor ellipse");
        Check(Map.TryGetOilFieldCenter(new Vector3(-2, 0, -7), out Vector3 nearerCenter) && nearerCenter == new Vector3(-1, 0, -7),
            "Overlapping oilfield ellipses select the nearest center");
        Check(Map.TryGetOilFieldCenter(new Vector3(-2.5f, 0, -7), out Vector3 tiedCenter) && tiedCenter == new Vector3(-4, 0, -7),
            "Equally near oilfield centers retain metadata order like the server");
        Receive("UNIT 0 101 7 -9 5 1");
        Invoke("SelectUnit", Unit());
        Units.Camera.Position = new Vector3(0, 32, 22);
        Units.Camera.LookAt(Vector3.Zero);
        Units.Camera.Size = 30;
        ChooseBuilding(9);
        int before = _commands.Count;
        Click(0, -5);
        Check(Placement.Active && !Placement.CanPlace && Placement.BlockReason.Contains(Lang.T("시추탑은 유전 지대에만 지을 수 있습니다.")) && _commands.Count == before,
            "Derricks reject ordinary grass without sending BUILD");
        Click(4.5f, -7);
        Check(!Placement.CanPlace && Placement.BlockReason.Contains(Lang.T("시추탑은 유전 지대에만 지을 수 있습니다.")) && _commands.Count == before,
            "An ordinary road cannot be used as an oilfield");
        Click(-1.8f, 0);
        Check(!Placement.CanPlace && _commands.Count == before,
            "A click just outside the oilfield cannot grid-snap back onto its center");
        Placement.UpdatePreview(Screen(-3.2f, .4f));
        Check(Placement.CanPlace && Placement.PlacementPosition == new Vector3(-4, 0, 0),
            "A click inside the oil ellipse snaps the derrick to its one shared center despite R cells");
        Check(Issue(-4, 0, 4, 4)?.Contains(Lang.T("도로에는 건물을 지을 수 없습니다.")) == true,
            "An oilfield remains reserved against other building types");
        Click(6, 0);
        Check(!Placement.CanPlace && Placement.BlockReason.Contains(Lang.T("벽이나 나무가 있는 곳에는 지을 수 없습니다.")) && _commands.Count == before,
            "An oilfield does not bypass physical terrain obstacles");
        Receive("UNIT 0 102 7 -4 0 1");
        Click(-4, 0);
        Check(!Placement.CanPlace && Placement.BlockReason.Contains(Lang.T("유닛이 있는 곳에는 지을 수 없습니다.")) && _commands.Count == before,
            "Units still obstruct oilfield construction");
        Receive("REMOVE 102");
        Click(-3.2f, .4f);
        Check(!Placement.Active && _commands.Count == before + 1 && _commands[^1] == "BUILD 7 -4 0 101" &&
            Buildings.LiveBuildings.Count == 0,
            "Derrick request sends the appended type and exact site center without speculative creation");
        Receive("BUILDING 7 507 1 -4 0 0");
        Receive("CONSTRUCTION 507 25 7");
        Check(Buildings.TryGetBuilding(507, out Building derrick) && derrick.BuildingType == BuildingCatalog.OilDerrick &&
            derrick.IsUnderConstruction, "Type 7 receives ordinary authoritative construction snapshots");
        ChooseBuilding(9);
        Click(-4, 0);
        Check(!Placement.CanPlace && Placement.BlockReason.Contains(Lang.T("이미 시추탑이 있는 유전입니다.")) && _commands.Count == before + 1,
            "An unfinished derrick occupies the entire oilfield");
        Receive("CONSTRUCTION 507 100 7");
        Placement.UpdatePreview(Screen(-4, 0));
        Check(!Placement.CanPlace && Placement.BlockReason.Contains(Lang.T("이미 시추탑이 있는 유전입니다.")),
            "A completed derrick retains its site occupancy");
        Receive("REMOVE 507");
        Placement.UpdatePreview(Screen(-4, 0));
        Check(Placement.CanPlace, "Server removal releases the oilfield for another derrick");
        Receive($"MAP 2 {Map.MapHash}");
        Check(!Placement.Active, "Map resynchronization cancels the snapped oilfield preview");
    }

    private void Click(float x, float z)
    {
        using var press = new InputEventMouseButton { Position = Screen(x, z), ButtonIndex = MouseButton.Left, Pressed = true };
        _input._UnhandledInput(press);
        using var release = new InputEventMouseButton { Position = Screen(x, z), ButtonIndex = MouseButton.Left, Pressed = false };
        _input._UnhandledInput(release);
        _input._PhysicsProcess(0);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
