using Godot;
using System;
using System.Collections.Generic;

// 화면 밖 아군 건물·파일럿이 맞으면 가장자리에 방향 화살표를 띄웁니다. 서버 메시지를
// 새로 받지 않고 Main이 HP 감소를 알려 줍니다. 화살표를 누르면 그곳으로 카메라가 갑니다.
// HUD 판에 가려진 곳도 화면 밖으로 보고, 화살표는 판을 피해 화면 안쪽으로 비켜 그립니다.
public partial class AttackAlerts : Control
{
    public Camera3D Camera { get; set; }
    // 화살표가 피할 HUD 판(미니맵·정보 패널·명령 격자·상단 띠 등). Main이 채웁니다.
    public IReadOnlyList<Control> Panels { get; set; } = Array.Empty<Control>();
    public event Action<Vector3> FocusRequested;

    private const ulong LifetimeMs = 4000;
    private const float EdgeMargin = 46;
    private const float ClickRadius = 34;
    private const float ArrowRadius = 19;
    private const float PanelGap = 6;

    private sealed class Alert
    {
        public Vector3 Position;
        public bool Building;
        public ulong StartMs;
    }

    private readonly Dictionary<uint, Alert> _alerts = new();

    public override void _Ready()
    {
        Name = "AttackAlerts";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    // 화살표를 띄웠으면(화면 밖이면) true.
    public bool Notify(uint id, Vector3 position, bool building)
    {
        if (!GodotObject.IsInstanceValid(Camera) || IsOnScreen(position))
        {
            _alerts.Remove(id);
            QueueRedraw();
            return false;
        }
        _alerts[id] = new Alert { Position = position, Building = building, StartMs = Time.GetTicksMsec() };
        QueueRedraw();
        return true;
    }

    public void Clear()
    {
        _alerts.Clear();
        QueueRedraw();
    }

    public bool IsOnScreen(Vector3 world)
    {
        if (Camera.IsPositionBehind(world)) return false;
        Vector2 point = Camera.UnprojectPosition(world);
        return GetViewport().GetVisibleRect().Grow(-24).HasPoint(point) && !Covered(point, 0);
    }

    // 보이는 HUD 판이나 그 판에서 삐져나온 탭(생산 패널의 명령·생산 탭 등)이 이 점을 덮는지.
    public bool Covered(Vector2 point, float margin)
    {
        foreach (Control panel in Panels)
            if (GodotObject.IsInstanceValid(panel) && panel.IsVisibleInTree() && Covers(panel, point, margin, 2)) return true;
        return false;
    }

    private static bool Covers(Control control, Vector2 point, float margin, int depth)
    {
        // 마우스를 무시하는 배치용 줄(탭 줄 등)과 화면 전체에 깔린 층(파일럿 상점)은 자기 영역이 아니라 안의 판만 가립니다.
        bool strip = control is not PanelContainer && control.MouseFilter == MouseFilterEnum.Ignore &&
            (control is Container || control.GetGlobalRect().Encloses(control.GetViewportRect()));
        if (!strip && control.GetGlobalRect().Grow(margin).HasPoint(point)) return true;
        if (depth == 0) return false;
        foreach (Node child in control.GetChildren())
            if (child is Control part && part.Visible && Covers(part, point, margin, depth - 1)) return true;
        return false;
    }

    public override void _Process(double delta)
    {
        if (_alerts.Count == 0) return;
        ulong now = Time.GetTicksMsec();
        var expired = new List<uint>();
        foreach ((uint id, Alert alert) in _alerts)
            if (now - alert.StartMs >= LifetimeMs || IsOnScreen(alert.Position)) expired.Add(id);
        foreach (uint id in expired) _alerts.Remove(id);
        QueueRedraw();
    }

    // 화살표 근처 클릭만 가로채고 나머지는 전장 입력으로 흘려보냅니다.
    public override void _Input(InputEvent @event)
    {
        if (_alerts.Count == 0 || @event is not InputEventMouseButton
            { Pressed: true, ButtonIndex: MouseButton.Left } button) return;
        foreach ((uint id, Alert alert) in _alerts)
        {
            if (button.Position.DistanceTo(EdgePoint(alert.Position)) > ClickRadius) continue;
            _alerts.Remove(id);
            QueueRedraw();
            FocusRequested?.Invoke(alert.Position);
            GetViewport().SetInputAsHandled();
            return;
        }
    }

    public Vector2 EdgePoint(Vector3 world)
    {
        Rect2 rect = GetViewport().GetVisibleRect();
        Vector2 center = rect.GetCenter();
        Vector2 point = Camera.IsPositionBehind(world)
            ? center + (center - Camera.UnprojectPosition(world))
            : Camera.UnprojectPosition(world);
        Vector2 direction = point - center;
        if (direction.LengthSquared() < 1) direction = Vector2.Up;
        float scale = Mathf.Min(
            (rect.Size.X * .5f - EdgeMargin) / Mathf.Max(1, Mathf.Abs(direction.X)),
            (rect.Size.Y * .5f - EdgeMargin) / Mathf.Max(1, Mathf.Abs(direction.Y)));
        Vector2 edge = center + direction * Mathf.Min(1, scale);
        // 판에 걸리면 같은 방향선을 따라 화면 안쪽으로 비켜, 화살표가 HUD 위에 겹치지 않습니다.
        for (int step = 0; step < 120 && Covered(edge, ArrowRadius + PanelGap) && edge.DistanceSquaredTo(center) > 36; step++)
            edge = edge.MoveToward(center, 6);
        return edge;
    }

    public override void _Draw()
    {
        if (!GodotObject.IsInstanceValid(Camera)) return;
        ulong now = Time.GetTicksMsec();
        foreach (Alert alert in _alerts.Values)
        {
            Vector2 at = EdgePoint(alert.Position);
            Vector2 direction = (Camera.UnprojectPosition(alert.Position) - GetViewport().GetVisibleRect().GetCenter()).Normalized();
            if (direction.LengthSquared() < .5f) direction = Vector2.Up;
            float age = (now - alert.StartMs) / (float)LifetimeMs;
            float blink = .65f + .35f * Mathf.Sin(now / 90f);
            Color color = Minimap.EnemyColor with { A = blink * (1 - Mathf.Max(0, age - .75f) / .25f) };
            DrawCircle(at, ArrowRadius, Hud.IronDeep with { A = .82f }, antialiased: true);
            DrawArc(at, ArrowRadius, 0, Mathf.Tau, 32, color, 2.5f, true);
            Vector2 side = new(-direction.Y, direction.X);
            DrawColoredPolygon(new[]
            {
                at + direction * 13, at - direction * 7 + side * 8, at - direction * 3, at - direction * 7 - side * 8
            }, color);
            // 건물은 사각, 파일럿은 마름모로 구분합니다.
            if (alert.Building) DrawRect(new Rect2(at - Vector2.One * 3, Vector2.One * 6), Colors.White);
            else DrawColoredPolygon(new[]
            {
                at + Vector2.Up * 4, at + Vector2.Right * 4, at + Vector2.Down * 4, at + Vector2.Left * 4
            }, Colors.White);
        }
    }
}
