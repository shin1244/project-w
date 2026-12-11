using Godot;
using System;
using System.Collections.Generic;

// 화면 밖 아군 건물·영웅이 맞으면 가장자리에 방향 화살표를 띄웁니다. 서버 메시지를
// 새로 받지 않고 Main이 HP 감소를 알려 줍니다. 화살표를 누르면 그곳으로 카메라가 갑니다.
public partial class AttackAlerts : Control
{
    public Camera3D Camera { get; set; }
    public event Action<Vector3> FocusRequested;

    private const ulong LifetimeMs = 4000;
    private const float EdgeMargin = 46;
    private const float ClickRadius = 34;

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

    public void Notify(uint id, Vector3 position, bool building)
    {
        if (!GodotObject.IsInstanceValid(Camera) || IsOnScreen(position))
        {
            _alerts.Remove(id);
            QueueRedraw();
            return;
        }
        _alerts[id] = new Alert { Position = position, Building = building, StartMs = Time.GetTicksMsec() };
        QueueRedraw();
    }

    public void Clear()
    {
        _alerts.Clear();
        QueueRedraw();
    }

    private bool IsOnScreen(Vector3 world)
    {
        if (Camera.IsPositionBehind(world)) return false;
        Vector2 point = Camera.UnprojectPosition(world);
        return GetViewport().GetVisibleRect().Grow(-24).HasPoint(point);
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

    private Vector2 EdgePoint(Vector3 world)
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
        return center + direction * Mathf.Min(1, scale);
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
            Color color = new Color("ff635f") with { A = blink * (1 - Mathf.Max(0, age - .75f) / .25f) };
            DrawCircle(at, 19, Hud.IronDeep with { A = .82f }, antialiased: true);
            DrawArc(at, 19, 0, Mathf.Tau, 32, color, 2.5f, true);
            Vector2 side = new(-direction.Y, direction.X);
            DrawColoredPolygon(new[]
            {
                at + direction * 13, at - direction * 7 + side * 8, at - direction * 3, at - direction * 7 - side * 8
            }, color);
            // 건물은 사각, 영웅은 마름모로 구분합니다.
            if (alert.Building) DrawRect(new Rect2(at - Vector2.One * 3, Vector2.One * 6), Colors.White);
            else DrawColoredPolygon(new[]
            {
                at + Vector2.Up * 4, at + Vector2.Right * 4, at + Vector2.Down * 4, at + Vector2.Left * 4
            }, Colors.White);
        }
    }
}
