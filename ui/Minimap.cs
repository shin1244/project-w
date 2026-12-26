using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// 지형은 변경될 때만 다시 만들고, 표식은 서버가 알려준 현재 목록에서 그립니다.
public partial class Minimap : Control
{
    [Export] public MapWorld Map;
    [Export] public UnitManager Units;
    [Export] public BuildingManager Buildings;
    public event Action<Vector3> CameraMoveRequested;
    public event Action<Vector3> MoveRequested;
    // Alt+click or G+click: a team signal at that point (docs/signals.md).
    public event Action<Vector3> SignalRequested;
    // A then left-click on the minimap: attack-move there without moving the camera (SC2-style).
    public event Action<Vector3> AttackRequested;
    public Func<bool> AttackTargeting { get; set; }
    public TeamSignals Signals { get; set; }

    public uint Team { get; private set; }
    private uint DisplayTeam => Units?.DisplayTeam ?? Team;
    public TributeSnapshot Tribute { get; private set; }
    // 진영색 코발트(TeamMaterials.FriendlyColor)를 미니맵 점 크기에서도 읽히게 밝힌 값. 초록 지형 위 초록 점은 묻힙니다.
    public static readonly Color AllyColor = new("5b9bff");
    public static readonly Color EnemyColor = new("ff635f");
    public static readonly Color NeutralColor = new("e8c35a");
    private static readonly Color MarkerOutline = new("101b1a");
    private const float Padding = 4;
    private const float UnitRadius = 2.3f;
    private ImageTexture _terrain;
    private MapWorld _terrainMap;
    private uint _terrainVersion;
    private Texture2D _compass;
    private bool _dragging;
    private Transform3D _cameraTransform;
    private float _cameraSize;
    private Rect2 _screenRect;
    private Camera3D Camera => GodotObject.IsInstanceValid(Units) ? Units.Camera : null;

    // 나침반 모양: 화면 왼쪽 가장자리에서 뻗은 철제 팔이 둥근 황동 테를 붙잡고, 테 안의 유리에 지도가 보입니다(docs/hud-style.md#미니맵).
    // 지도는 유리 원의 지름에 맞추고, 원 밖으로 나가는 네 귀퉁이(전장 바깥)는 그리지 않습니다.
    private const float BezelWidth = 20, PlateInset = 4, GridOverscan = 1.12f;
    // Dark blue-black glass; the cells outside the arena are cut away so the glass shows there.
    private static readonly Color Glass = new("192633");
    public Vector2 DialCenter => new(Size.X * .5f, Size.Y * .5f);
    public float DialRadius => Mathf.Max(0, Mathf.Min(Size.X, Size.Y) * .5f - PlateInset);
    public float GlassRadius => Mathf.Max(0, DialRadius - BezelWidth);

    // 맵의 실제 비율을 유지해 가로/세로 크기가 달라도 원과 사각형이 왜곡되지 않습니다.
    public Rect2 MapRect
    {
        get
        {
            if (!GodotObject.IsInstanceValid(Map) || !Map.HasMap) return default;
            float glass = GlassRadius - Padding * .5f;
            if (glass <= 0) return default;
            Vector2 grid = new(Map.GridSize.X, Map.GridSize.Y);
            // The arena is an oval inside the grid with empty cells around it, so the grid may run a little past the glass.
            Vector2 fitted = grid * (glass * 2 * GridOverscan / grid.X);
            return new Rect2(DialCenter - fitted * .5f, fitted);
        }
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        MouseForcePassScrollEvents = false;
        TextureFilter = TextureFilterEnum.Linear;
        ClipContents = false;
        _compass = GD.Load<Texture2D>("res://ui/hud/compass.svg");
        Resized += Invalidate;
        GetWindow().FocusExited += CancelDrag;
        Invalidate();
    }

    public void SetTeam(uint team) { Team = team; Invalidate(); }
    public void Reset() { Team = 0; Tribute = null; _ether = Array.Empty<EtherSnapshot>(); CancelDrag(); Invalidate(); }
    public void SetTribute(TributeSnapshot tribute) { Tribute = tribute; Invalidate(); }
    private EtherSnapshot[] _ether = Array.Empty<EtherSnapshot>();
    private uint _etherTick;
    // 에테르 분출구·가스통도 모두에게 공개된다. 가스가 있거나 예고된 것만 그린다.
    public void SetEther(IEnumerable<EtherSourceView> sources)
    {
        _ether = sources.Where(s => GodotObject.IsInstanceValid(s) && s.Snapshot.Id != 0).Select(s => s.Snapshot).ToArray();
        Invalidate();
    }
    public void SetEtherTick(uint tick)
    {
        if (_etherTick / InterpolationClock.TickRate != tick / InterpolationClock.TickRate && _ether.Any(e => e.NextTick != 0)) Invalidate();
        _etherTick = tick;
    }
    public void Invalidate() => QueueRedraw();

    public override void _Process(double delta)
    {
        Camera3D camera = Camera;
        if (!GodotObject.IsInstanceValid(camera)) return;
        Rect2 screen = GetViewport().GetVisibleRect();
        if (_cameraTransform == camera.GlobalTransform && _cameraSize == camera.Size && _screenRect == screen) return;
        _cameraTransform = camera.GlobalTransform;
        _cameraSize = camera.Size;
        _screenRect = screen;
        Invalidate();
    }

    // 미니맵 밖에서 놓아도 드래그가 끝나며, 전장 선택/명령으로 이어지지 않습니다.
    public override void _Input(InputEvent @event)
    {
        if (!_dragging) return;
        if (@event is InputEventKey { Pressed: true, Keycode: Key.Escape } ||
            @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
            CancelDrag();
        else if (@event is InputEventMouseMotion motion)
            Pan(GetGlobalTransformWithCanvas().AffineInverse() * motion.Position, true);
        else if (@event is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } release)
        {
            Pan(GetGlobalTransformWithCanvas().AffineInverse() * release.Position, true);
            CancelDrag();
        }
        else return;
        GetViewport().SetInputAsHandled();
    }

    private void CancelDrag() => _dragging = false;

    private bool Pan(Vector2 local, bool clamp)
    {
        if (!TryMapToWorld(local, out Vector3 world, clamp)) return false;
        CameraMoveRequested?.Invoke(world);
        return true;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true } button)
        {
            if (button.ButtonIndex == MouseButton.Left && (button.AltPressed || Input.IsPhysicalKeyPressed(Key.G)))
            {
                if (Team != 0 && GodotObject.IsInstanceValid(Map) && Map.IsSynchronized && TryMapToWorld(button.Position, out Vector3 signal))
                    SignalRequested?.Invoke(signal);
            }
            else if (button.ButtonIndex == MouseButton.Left && AttackTargeting?.Invoke() == true)
            {
                if (Team != 0 && GodotObject.IsInstanceValid(Map) && Map.IsSynchronized &&
                    TryMapToWorld(button.Position, out Vector3 attack)) AttackRequested?.Invoke(attack);
            }
            else if (button.ButtonIndex == MouseButton.Left) _dragging = Pan(button.Position, false);
            else if (button.ButtonIndex == MouseButton.Right && Team != 0 &&
                GodotObject.IsInstanceValid(Map) && Map.IsSynchronized &&
                TryMapToWorld(button.Position, out Vector3 world)) MoveRequested?.Invoke(world);
        }
        // 미니맵에서 처리한 입력과 여백/휠 입력 모두 전장으로 전달하지 않습니다.
        if (@event is InputEventMouse) AcceptEvent();
    }

    public override void _Draw()
    {
        if (_compass == null) return;
        DrawMountArm();
        DrawDial();
        Rect2 mapRect = MapRect;
        if (mapRect.Size == Vector2.Zero) { DrawBezel(); DrawArmClamp(); return; }
        RefreshTerrain();
        if (_terrain == null) { DrawBezel(); DrawArmClamp(); return; }
        DrawGlassTerrain(mapRect);
        Rect2 cameraRect = CameraRect;
        if (cameraRect.HasArea())
        {
            Vector2[] outline = CameraOutline(cameraRect);
            DrawPolyline(outline, new Color("101b1acc"), 3, true);
            DrawPolyline(outline, new Color("ffe082"), 2, true);
        }
        DrawBezel();
        DrawArmClamp();
        if ((Team == 0 && Units?.Spectating != true) || !Map.IsSynchronized) return;

        // 건물 잔상은 작고 흐린 점으로, 실제 건물보다 먼저 그려 겹치면 실제 건물이 이깁니다.
        if (GodotObject.IsInstanceValid(Buildings))
            foreach (Building ghost in Buildings.GhostBuildings)
            {
                if (!GodotObject.IsInstanceValid(ghost) || ghost.IsQueuedForDeletion() ||
                    !TryWorldToMap(ghost.GlobalPosition, out Vector2 ghostPoint)) continue;
                ghostPoint = KeepMarkerInside(ghostPoint, 4, mapRect);
                DrawRect(new Rect2(ghostPoint - Vector2.One * 2, Vector2.One * 4),
                    EnemyColor with { A = .45f });
            }
        // 건물은 서버가 공개한 목록을 그대로 표시합니다. 유닛의 적 시야 여부도 UNIT/HIDE가 결정합니다.
        if (GodotObject.IsInstanceValid(Buildings))
            foreach (Building building in Buildings.LiveBuildings)
            {
                if (!GodotObject.IsInstanceValid(building) || !building.IsVisibleInTree() || building.IsQueuedForDeletion() ||
                    !TryWorldToMap(building.GlobalPosition, out Vector2 point)) continue;
                if (building.IsGhost)
                {
                    point = KeepMarkerInside(point, 4, mapRect);
                    DrawRect(new Rect2(point - Vector2.One * 2, Vector2.One * 4), EnemyColor with { A = .45f });
                    continue;
                }
                float side = building.BuildingType == 0 ? 8 : 6;
                point = KeepMarkerInside(point, side * .5f + 1, mapRect);
                var rect = new Rect2(point - Vector2.One * side * .5f, Vector2.One * side);
                DrawRect(rect.Grow(1), MarkerOutline);
                DrawRect(rect, building.SideId == DisplayTeam ? AllyColor : EnemyColor);
            }
        if (GodotObject.IsInstanceValid(Units))
            foreach (Unit unit in Units.LiveUnits)
            {
                if (!GodotObject.IsInstanceValid(unit) || unit.IsDying || unit.IsQueuedForDeletion() ||
                    !TryWorldToMap(unit.GlobalPosition, out Vector2 point)) continue;
                point = KeepMarkerInside(point, UnitRadius + 1, mapRect);
                if (unit.UnitType == UnitCatalog.SiegeRam)
                {
                    point = KeepMarkerInside(point, 7, mapRect);
                    Color ramColor = unit.Team == DisplayTeam ? AllyColor : EnemyColor;
                    DrawRect(new Rect2(point - new Vector2(6, 4), new Vector2(12, 8)), MarkerOutline);
                    DrawRect(new Rect2(point - new Vector2(5, 3), new Vector2(10, 6)), ramColor);
                    DrawLine(point - new Vector2(2, 3), point - new Vector2(2, -3), MarkerOutline, 2);
                    DrawLine(point + new Vector2(2, 3), point + new Vector2(2, -3), MarkerOutline, 2);
                    continue;
                }
                bool pilot = UnitCatalog.IsPilot(unit.UnitType);
                bool ownPilot = pilot && Units.CanControl(unit);
                float radius = pilot ? 4.2f : UnitRadius;
                point = KeepMarkerInside(point, radius + 2, mapRect);
                // Pilots carry the fight, so every pilot (not just the local one) is a large
                // white-ringed dot in team colour; the local pilot keeps a gold centre.
                if (pilot) DrawCircle(point, radius + 1.6f, Colors.White, antialiased: true);
                DrawCircle(point, radius + .8f, MarkerOutline, antialiased: true);
                DrawCircle(point, radius, unit.Team == 0 ? NeutralColor :
                    unit.Team == DisplayTeam ? AllyColor : EnemyColor, antialiased: true);
                if (ownPilot) DrawCircle(point, 1.8f, new Color("f5e4a5"), antialiased: true);
            }
        // 이벤트 위치는 모든 팀에 공개된다. 전장의 안개와 별개로 한타 위치를 안내한다.
        if (Tribute is { Active: true } tribute && TryWorldToMap(tribute.Position, out Vector2 objective))
        {
            objective = KeepMarkerInside(objective, 7, mapRect);
            Color color = tribute.Channeling ? tribute.CapturerTeam == DisplayTeam ? AllyColor : EnemyColor : new Color("e5bc69");
            DrawCircle(objective, 7, MarkerOutline, antialiased: true);
            Vector2[] diamond = { objective + new Vector2(0, -6), objective + new Vector2(5, 0),
                objective + new Vector2(0, 6), objective + new Vector2(-5, 0) };
            DrawColoredPolygon(diamond, color);
            DrawCircle(objective, 2, new Color("765897"), antialiased: true);
        }
        foreach (var ether in _ether)
        {
            bool warned = ether.Warned(_etherTick);
            if ((!ether.HasGas && !warned) || !TryWorldToMap(ether.Position, out Vector2 vent)) continue;
            vent = KeepMarkerInside(vent, 6, mapRect);
            float size = ether.Canister ? 2.6f : 4.5f;
            DrawCircle(vent, size + 1.2f, MarkerOutline, antialiased: true);
            if (ether.HasGas) DrawCircle(vent, size, EtherSourceView.Mint, antialiased: true);
            if (warned) DrawArc(vent, size + 3, 0, Mathf.Tau, 24, EtherSourceView.Mint, 1.4f, true);
        }
        DrawSignals(mapRect);
    }

    // The dark glass behind the map, inside the bezel.
    private void DrawDial()
    {
        Vector2 c = DialCenter;
        float r = DialRadius;
        if (r <= 0) return;
        DrawCircle(c + new Vector2(0, 2), r + 2, new Color(0, 0, 0, .35f), antialiased: true);
        DrawCircle(c, GlassRadius, Glass, antialiased: true);
    }

    // The terrain shows only where the grid and the round glass overlap.
    private void DrawGlassTerrain(Rect2 mapRect)
    {
        Vector2 c = DialCenter;
        float r = GlassRadius;
        const int steps = 96;
        var points = new Vector2[steps];
        var uvs = new Vector2[steps];
        for (int i = 0; i < steps; i++)
        {
            float angle = Mathf.Tau * i / steps;
            Vector2 point = (c + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r).Clamp(mapRect.Position, mapRect.End);
            points[i] = point;
            uvs[i] = (point - mapRect.Position) / mapRect.Size;
        }
        DrawPolygon(points, new[] { Colors.White }, uvs, _terrain);
    }

    // The camera's box, pulled inside the glass so it never crosses the bezel.
    private Vector2[] CameraOutline(Rect2 rect)
    {
        var outline = new List<Vector2>();
        Vector2[] corners = { rect.Position, new(rect.End.X, rect.Position.Y), rect.End, new(rect.Position.X, rect.End.Y), rect.Position };
        for (int i = 0; i < 4; i++)
            for (int step = 0; step <= 8; step++)
                outline.Add(KeepInsideGlass(corners[i].Lerp(corners[i + 1], step / 8f), 1));
        return outline.ToArray();
    }

    private Vector2 KeepInsideGlass(Vector2 point, float margin)
    {
        Vector2 offset = point - DialCenter;
        float limit = Mathf.Max(0, GlassRadius - margin);
        return offset.Length() > limit ? DialCenter + offset.Normalized() * limit : point;
    }

    // The pocket-watch bezel: brass rims around a dark band with the four bearings, and the crown on top.
    private void DrawBezel()
    {
        // The 256 x 300 drawing includes the watch bow above the 244-wide dial.
        // The crown extends beyond the panel without intercepting clicks on the map.
        float scale = DialRadius / 122f;
        if (scale <= 0) return;
        Vector2 c = DialCenter;
        DrawTextureRect(_compass, new Rect2(c - new Vector2(128, 172) * scale,
            new Vector2(256, 300) * scale), false);
        Font font = GetThemeDefaultFont();
        int size = Mathf.Max(9, Mathf.RoundToInt(14 * scale));
        foreach (var (letter, direction) in new[] { ("N", Vector2.Up), ("E", Vector2.Right),
                     ("S", Vector2.Down), ("W", Vector2.Left) })
        {
            Vector2 pos = c + direction * (114 * scale);
            pos.X -= font.GetStringSize(letter, fontSize: size).X * .5f;
            pos.Y += (font.GetAscent(size) - font.GetDescent(size)) * .5f;
            DrawString(font, pos.Round() + Vector2.Down, letter, HorizontalAlignment.Left, -1, size, new Color("d6b982"));
            DrawString(font, pos.Round(), letter, HorizontalAlignment.Left, -1, size, new Color("181510"));
        }
    }

    // The arm that holds the compass: a bolted plate on the screen's left edge, a riveted girder with a
    // brace under it, and a brass collar gripping the bezel. Drawn outside the control, so it takes no clicks.
    private const float ArmAngle = 222 * Mathf.Pi / 180;

    private Vector2 ArmGrip => DialCenter + Vector2.FromAngle(ArmAngle) * (DialRadius - 6);

    private (Vector2 pivot, Vector2 foot, float edge) ArmMount()
    {
        float edge = -GetGlobalRect().Position.X;
        Vector2 grip = ArmGrip;
        float span = grip.X - edge;
        Vector2 pivot = new(edge + 13, grip.Y - span * .62f);
        return (pivot, new Vector2(edge + 9, pivot.Y + 46), edge);
    }

    private void DrawMountArm()
    {
        if (DialRadius <= 0) return;
        var (pivot, foot, edge) = ArmMount();
        Vector2 grip = ArmGrip;
        if (grip.X - edge < 20) return;
        var shadow = new Color(0, 0, 0, .35f);
        Vector2 drop = new(0, 3);
        Vector2 braceEnd = pivot.Lerp(grip, .55f);
        var plate = new Rect2(edge - 2, pivot.Y - 26, 18, foot.Y - pivot.Y + 52);
        // Shadows first, so the whole bracket sits on the field.
        DrawLine(pivot + drop, grip + drop, shadow, 16, true);
        DrawLine(foot + drop, braceEnd + drop, shadow, 8, true);
        DrawRect(new Rect2(plate.Position + drop, plate.Size + new Vector2(2, 0)), shadow);

        // Brace: a round rod from the lower bolt to the girder's middle.
        DrawLine(foot, braceEnd, Hud.Outline, 8, true);
        DrawLine(foot, braceEnd, Hud.WornBrass.Darkened(.25f), 5, true);
        DrawLine(foot, braceEnd, Hud.AccentBrass with { A = .45f }, 1.5f, true);

        // Girder: cast iron with brass flanges and lightening holes.
        Vector2 along = (grip - pivot).Normalized(), across = along.Orthogonal();
        const float half = 7;
        Vector2[] body = { pivot + across * half, grip + across * half, grip - across * half, pivot - across * half };
        DrawColoredPolygon(body, Hud.MetalPanel);
        DrawPolyline(new[] { body[0], body[1], body[2], body[3], body[0] }, Hud.Outline, 2, true);
        DrawLine(body[3] + across * 1.5f, body[2] + across * 1.5f, Hud.AccentBrass with { A = .8f }, 2, true);
        DrawLine(body[0] - across * 1.5f, body[1] - across * 1.5f, Hud.WornBrass.Darkened(.35f), 2, true);
        float length = pivot.DistanceTo(grip);
        for (float t = 22; t < length - 16; t += 15)
        {
            Vector2 hole = pivot + along * t;
            DrawCircle(hole, 3.2f, Hud.Outline, antialiased: true);
            DrawArc(hole, 3.2f, Mathf.Pi * .1f, Mathf.Pi * .9f, 6, Hud.WornBrass with { A = .6f }, 1, true);
        }

        // Wall plate on the screen edge, two bolts, and the pivot boss.
        DrawRect(plate.Grow(1), Hud.Outline);
        DrawRect(plate, Hud.MetalPanel);
        DrawRect(new Rect2(plate.End.X - 3, plate.Position.Y + 2, 2, plate.Size.Y - 4), Hud.WornBrass);
        Bolt(new Vector2(edge + 6, plate.Position.Y + 8), 3.5f);
        Bolt(new Vector2(edge + 6, plate.End.Y - 8), 3.5f);
        Bolt(foot, 4.5f);
        Bolt(pivot, 8);
        DrawArc(pivot, 5, 0, Mathf.Tau, 16, Hud.Outline, 1.5f, true);
    }

    // The collar that grips the bezel, drawn over it.
    private void DrawArmClamp()
    {
        float r = DialRadius;
        if (r <= 0 || ArmGrip.X + GetGlobalRect().Position.X < 20) return;
        Vector2 c = DialCenter;
        float spread = 15f / r;
        float from = ArmAngle - spread, to = ArmAngle + spread;
        var band = new List<Vector2>();
        for (int i = 0; i <= 8; i++) band.Add(c + Vector2.FromAngle(Mathf.Lerp(from, to, i / 8f)) * (r + 4));
        for (int i = 8; i >= 0; i--) band.Add(c + Vector2.FromAngle(Mathf.Lerp(from, to, i / 8f)) * (r - 17));
        Vector2[] points = band.ToArray();
        DrawColoredPolygon(points.Select(p => p + new Vector2(0, 2)).ToArray(), new Color(0, 0, 0, .35f));
        DrawColoredPolygon(points, Hud.WornBrass.Darkened(.1f));
        DrawPolyline(band.Append(band[0]).ToArray(), Hud.Outline, 2, true);
        DrawArc(c, r + 2, from + .02f, to - .02f, 8, Hud.AccentBrass with { A = .7f }, 1.5f, true);
        foreach (float a in new[] { from + spread * .45f, to - spread * .45f })
            Bolt(c + Vector2.FromAngle(a) * (r - 7), 3);
    }

    private void Bolt(Vector2 centre, float radius)
    {
        DrawCircle(centre, radius + 1, Hud.Outline, antialiased: true);
        DrawCircle(centre, radius, Hud.WornBrass, antialiased: true);
        DrawCircle(centre - Vector2.One * radius * .3f, radius * .45f, Hud.AccentBrass with { A = .75f }, antialiased: true);
    }

    private void DrawSignals(Rect2 mapRect)
    {
        if (!GodotObject.IsInstanceValid(Signals)) return;
        ulong now = Time.GetTicksMsec();
        foreach (TeamSignals.Shown shown in Signals.Active)
        {
            if (!TryWorldToMap(shown.Signal.Position, out Vector2 point)) continue;
            point = KeepMarkerInside(point, 6, mapRect);
            Color color = TeamSignalKinds.Color(shown.Signal.Kind);
            float age = TeamSignals.Age(shown, now), pulse = Mathf.PosMod(age * 3, 1);
            DrawArc(point, 5 + 9 * (1 - pulse), 0, Mathf.Tau, 24, color with { A = 1 - pulse }, 2, true);
            DrawCircle(point, 4, MarkerOutline, antialiased: true);
            DrawCircle(point, 3, color, antialiased: true);
        }
    }

    public bool TryWorldToMap(Vector3 world, out Vector2 local)
    {
        local = default;
        Rect2 rect = MapRect;
        if (rect.Size == Vector2.Zero || !float.IsFinite(world.X) || !float.IsFinite(world.Z)) return false;
        Vector2 extent = new Vector2(Map.GridSize.X, Map.GridSize.Y) * Map.CellSize;
        Vector2 uv = (new Vector2(world.X, world.Z) - Map.GridOrigin) / extent;
        if (uv.X < 0 || uv.X > 1 || uv.Y < 0 || uv.Y > 1) return false;
        local = rect.Position + uv * rect.Size;
        return true;
    }

    public bool TryMapToWorld(Vector2 local, out Vector3 world, bool clamp = false)
    {
        world = default;
        Rect2 rect = MapRect;
        if (!rect.HasArea() || !float.IsFinite(local.X) || !float.IsFinite(local.Y) ||
            (!clamp && !rect.HasPoint(local))) return false;
        Vector2 uv = ((local - rect.Position) / rect.Size).Clamp(Vector2.Zero, Vector2.One);
        Vector2 point = Map.GridOrigin + uv * new Vector2(Map.GridSize.X, Map.GridSize.Y) * Map.CellSize;
        world = new Vector3(point.X, 0, point.Y);
        return true;
    }

    // 현재 카메라는 축에 정렬된 직교 투영입니다. 네 모서리의 지면 범위를 맵 안에서 잘라 표시합니다.
    public Rect2 CameraRect
    {
        get
        {
            Rect2 mapRect = MapRect;
            if (!mapRect.HasArea() || !GodotObject.IsInstanceValid(Camera)) return default;
            Rect2 screen = GetViewport().GetVisibleRect();
            Vector2 extent = new Vector2(Map.GridSize.X, Map.GridSize.Y) * Map.CellSize;
            Vector2 minimum = new(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 maximum = new(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < 4; i++)
            {
                Vector2 corner = new(i % 2 == 0 ? screen.Position.X : screen.End.X, i < 2 ? screen.Position.Y : screen.End.Y);
                if (!CameraNavigation.TryGroundPoint(Camera, corner, out Vector3 world)) return default;
                Vector2 mapped = mapRect.Position + (new Vector2(world.X, world.Z) - Map.GridOrigin) / extent * mapRect.Size;
                minimum = minimum.Min(mapped);
                maximum = maximum.Max(mapped);
            }
            return new Rect2(minimum, maximum - minimum).Intersection(mapRect);
        }
    }

    private Vector2 KeepMarkerInside(Vector2 point, float radius, Rect2 rect)
        => KeepInsideGlass(point.Clamp(rect.Position + Vector2.One * radius, rect.End - Vector2.One * radius), radius + 1);

    private void RefreshTerrain()
    {
        if (_terrain != null && _terrainMap == Map && _terrainVersion == Map.OcclusionVersion) return;
        using Image image = Map.CreateMinimapTerrainImage();
        if (image == null) return;
        ClearOutside(image);
        if (_terrain != null && _terrain.GetWidth() == image.GetWidth() && _terrain.GetHeight() == image.GetHeight())
            _terrain.Update(image);
        else
        {
            _terrain?.Dispose();
            _terrain = ImageTexture.CreateFromImage(image);
        }
        _terrainMap = Map;
        _terrainVersion = Map.OcclusionVersion;
    }

    // Pixels of the map's edge colour (cells outside the arena) become transparent.
    private static void ClearOutside(Image image)
    {
        if (image.GetWidth() == 0 || image.GetHeight() == 0) return;
        if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
        Color outside = image.GetPixel(0, 0);
        for (int y = 0; y < image.GetHeight(); y++)
            for (int x = 0; x < image.GetWidth(); x++)
                if (image.GetPixel(x, y).IsEqualApprox(outside)) image.SetPixel(x, y, Colors.Transparent);
    }

    public override void _ExitTree()
    {
        Resized -= Invalidate;
        GetWindow().FocusExited -= CancelDrag;
        _terrain?.Dispose();
    }
}
