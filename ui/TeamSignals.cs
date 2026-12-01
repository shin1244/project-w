using Godot;
using System;
using System.Collections.Generic;

// Shows team signals (pings) from the server: a marker on the battlefield, a line in the feed and,
// through Minimap, a pulse on the minimap. It also draws the G signal wheel. It sends nothing itself.
public partial class TeamSignals : Control
{
    public const ulong LifetimeMs = 3500;
    private const int FeedLines = 3;
    private const float MarkerRadius = 20, WheelRadius = 58, WheelDeadZone = 18;

    public readonly record struct Shown(SignalSnapshot Signal, string SenderName, ulong StartMs);

    public Camera3D Camera { get; set; }
    public Minimap Minimap { get; set; }
    public IReadOnlyList<Shown> Active => _active;
    // The feed lines, newest last, for checks and tooltips.
    public IEnumerable<string> FeedText
    {
        get { foreach (Shown shown in _active) yield return Line(shown); }
    }

    private readonly List<Shown> _active = new();
    private Vector2? _wheelCenter;
    private TeamSignalKind? _wheelChoice;
    private bool _crateAllowed;

    public override void _Ready()
    {
        Name = "TeamSignals";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public void Add(SignalSnapshot signal, string senderName)
    {
        _active.Add(new Shown(signal, senderName, Time.GetTicksMsec()));
        // Older signals give way so a busy team fight keeps the newest few readable.
        if (_active.Count > FeedLines * 2) _active.RemoveAt(0);
        Refresh();
    }

    public void Clear()
    {
        _active.Clear();
        ShowWheel(null, null);
        Refresh();
    }

    public void SetCrateAllowed(bool allowed) => _crateAllowed = allowed;

    public void ShowWheel(Vector2? center, TeamSignalKind? choice)
    {
        _wheelCenter = center;
        _wheelChoice = choice;
        QueueRedraw();
    }

    // The wheel's four directions: up attack, right going, down crate, left danger.
    // Null near the centre means "choose from what is under the cursor".
    public static TeamSignalKind? WheelChoice(Vector2 offset)
    {
        if (offset.Length() < WheelDeadZone) return null;
        if (Mathf.Abs(offset.X) > Mathf.Abs(offset.Y)) return offset.X > 0 ? TeamSignalKind.Going : TeamSignalKind.Danger;
        return offset.Y < 0 ? TeamSignalKind.Attack : TeamSignalKind.Crate;
    }

    private static Vector2 WheelDirection(TeamSignalKind kind) => kind switch
    {
        TeamSignalKind.Attack => Vector2.Up,
        TeamSignalKind.Going => Vector2.Right,
        TeamSignalKind.Crate => Vector2.Down,
        _ => Vector2.Left,
    };

    public override void _Process(double delta)
    {
        if (_active.Count == 0) return;
        ulong now = Time.GetTicksMsec();
        _active.RemoveAll(shown => now - shown.StartMs >= LifetimeMs);
        Refresh();
    }

    private void Refresh()
    {
        QueueRedraw();
        if (GodotObject.IsInstanceValid(Minimap)) Minimap.Invalidate();
    }

    // 0 at the start, 1 at the end of a signal's life.
    public static float Age(Shown shown, ulong now) => Mathf.Clamp((now - shown.StartMs) / (float)LifetimeMs, 0, 1);

    private static string Line(Shown shown) => $"{shown.SenderName}: {TeamSignalKinds.Label(shown.Signal.Kind)}";

    public override void _Draw()
    {
        ulong now = Time.GetTicksMsec();
        Font font = ThemeDB.FallbackFont;
        if (GodotObject.IsInstanceValid(Camera))
            foreach (Shown shown in _active)
            {
                Vector3 world = shown.Signal.Position;
                if (Camera.IsPositionBehind(world)) continue;
                DrawMarker(Camera.UnprojectPosition(world), shown.Signal.Kind, Age(shown, now));
            }

        int first = Math.Max(0, _active.Count - FeedLines);
        for (int i = first; i < _active.Count; i++)
        {
            Shown shown = _active[i];
            string text = Line(shown);
            const int size = 14;
            Vector2 textSize = font.GetStringSize(text, HorizontalAlignment.Left, -1, size);
            Vector2 at = new((Size.X - textSize.X) * .5f, 96 + (i - first) * (size + 6));
            float alpha = 1 - Mathf.Max(0, Age(shown, now) - .8f) / .2f;
            DrawStringOutline(font, at, text, HorizontalAlignment.Left, -1, size, 4, new Color("101820", alpha));
            DrawString(font, at, text, HorizontalAlignment.Left, -1, size, TeamSignalKinds.Color(shown.Signal.Kind) with { A = alpha });
        }

        if (_wheelCenter is Vector2 center) DrawWheel(center, font);
    }

    private void DrawMarker(Vector2 at, TeamSignalKind kind, float age)
    {
        Color color = TeamSignalKinds.Color(kind);
        Color outline = new("101820");
        // Two shrinking rings draw the eye first, then a steady icon stays until the signal ends.
        for (int ring = 0; ring < 2; ring++)
        {
            float t = Mathf.PosMod(age * 3 + ring * .5f, 1);
            DrawArc(at, MarkerRadius * (2.2f - 1.4f * t), 0, Mathf.Tau, 40, color with { A = (1 - t) * .9f }, 2.5f, true);
        }
        DrawCircle(at, MarkerRadius * .62f, outline with { A = .85f }, antialiased: true);
        DrawIcon(at, kind, MarkerRadius * .42f, color);
        DrawLine(at + new Vector2(0, MarkerRadius * .62f), at + new Vector2(0, MarkerRadius * 1.4f), color, 2, true);
    }

    // Simple shapes so the four kinds differ by outline as well as colour.
    public void DrawIcon(Vector2 at, TeamSignalKind kind, float r, Color color)
    {
        switch (kind)
        {
            case TeamSignalKind.Attack: // Crossed blades.
                DrawLine(at + new Vector2(-r, -r), at + new Vector2(r, r), color, 3, true);
                DrawLine(at + new Vector2(r, -r), at + new Vector2(-r, r), color, 3, true);
                break;
            case TeamSignalKind.Danger: // Warning triangle.
                DrawColoredPolygon(new[] { at + new Vector2(0, -r), at + new Vector2(r, r * .8f), at + new Vector2(-r, r * .8f) }, color);
                DrawLine(at + new Vector2(0, -r * .35f), at + new Vector2(0, r * .25f), new Color("101820"), 2);
                break;
            case TeamSignalKind.Going: // Arrow.
                DrawLine(at + new Vector2(-r, 0), at + new Vector2(r, 0), color, 3, true);
                DrawColoredPolygon(new[] { at + new Vector2(r * 1.1f, 0), at + new Vector2(r * .2f, -r * .8f), at + new Vector2(r * .2f, r * .8f) }, color);
                break;
            default: // Crate.
                DrawRect(new Rect2(at - Vector2.One * r * .85f, Vector2.One * r * 1.7f), color);
                DrawLine(at + new Vector2(-r * .85f, -r * .2f), at + new Vector2(r * .85f, -r * .2f), new Color("101820"), 2);
                break;
        }
    }

    private void DrawWheel(Vector2 center, Font font)
    {
        DrawCircle(center, WheelRadius + 26, new Color("101820b0"), antialiased: true);
        DrawArc(center, WheelDeadZone, 0, Mathf.Tau, 24, new Color("e4ede480"), 1.5f, true);
        foreach (TeamSignalKind kind in Enum.GetValues<TeamSignalKind>())
        {
            bool allowed = kind != TeamSignalKind.Crate || _crateAllowed;
            bool chosen = _wheelChoice == kind;
            Vector2 at = center + WheelDirection(kind) * WheelRadius;
            Color color = allowed ? TeamSignalKinds.Color(kind) : new Color("6c7470");
            DrawCircle(at, chosen ? 22 : 18, chosen ? color with { A = .35f } : new Color("101820"), antialiased: true);
            DrawArc(at, chosen ? 22 : 18, 0, Mathf.Tau, 32, color, chosen ? 2.5f : 1.5f, true);
            DrawIcon(at, kind, 8, color);
            string label = TeamSignalKinds.Label(kind);
            Vector2 size = font.GetStringSize(label, HorizontalAlignment.Left, -1, 12);
            Vector2 textAt = at + new Vector2(-size.X * .5f, kind == TeamSignalKind.Crate ? 36 : -26);
            DrawStringOutline(font, textAt, label, HorizontalAlignment.Left, -1, 12, 3, new Color("101820"));
            DrawString(font, textAt, label, HorizontalAlignment.Left, -1, 12, color);
        }
    }
}
