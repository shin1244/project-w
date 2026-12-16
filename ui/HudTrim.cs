using Godot;
using System.Collections.Generic;
using System.Linq;

// Brass pipes and gears filling the gaps between the bottom panels (minimap, selection, commands),
// drawn behind them so the separate plates still read as one machine. Decoration only: no input.
public partial class HudTrim : Control
{
    public Control[] Panels { get; set; } = System.Array.Empty<Control>();
    private readonly List<Rect2> _shown = new(), _current = new();

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Process(double delta)
    {
        _current.Clear();
        float bottom = GetViewportRect().Size.Y;
        foreach (var panel in Panels)
        {
            // The minion controller stays visible even when its plate is closed.
            if (!GodotObject.IsInstanceValid(panel) || !panel.IsVisibleInTree() ||
                panel is MinionPanel { IsMinionView: false }) continue;
            var rect = panel.GetGlobalRect();
            if (rect.End.Y > bottom - 16) _current.Add(rect);
        }
        _current.Sort((a, b) => a.Position.X.CompareTo(b.Position.X));
        if (_current.SequenceEqual(_shown)) return;
        _shown.Clear();
        _shown.AddRange(_current);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float bottom = GetViewportRect().Size.Y;
        for (int i = 0; i + 1 < _shown.Count; i++)
        {
            float left = _shown[i].End.X, right = _shown[i + 1].Position.X, gap = right - left;
            if (gap < 16) continue;
            // Half-hidden drive wheels sit behind the castings, with the pipe passing in front.
            float radius = Mathf.Min(30, gap * .32f);
            float pipeStart = left - 5;
            Vector2? pinion = null;
            float pinionTurn = 0;
            if (DialRim(_shown[i]) is { } rim)
            {
                // Beside the compass the drive wheel pokes out from behind the bezel, half of it hidden.
                // A small pinion on the pipe's axis meshes with it, and the pipe starts at the pinion's hub.
                const float pitch = .9f; // tooth contact radius as a share of the outer radius
                float reach = pitch * (DialGearRadius + PinionRadius);
                float dy = Mathf.Clamp(bottom - 17 - rim.Y, -reach, reach);
                Vector2 hub = rim + new Vector2(Mathf.Sqrt(reach * reach - dy * dy), dy);
                float toward = (hub - rim).Angle();
                // The big wheel shows a gap toward the pinion and the pinion a tooth toward the wheel.
                Gear(rim, DialGearRadius, DialGearTeeth, toward - GapCentre * Mathf.Tau / DialGearTeeth);
                pinion = hub;
                pinionTurn = toward + Mathf.Pi - ToothCentre * Mathf.Tau / PinionTeeth;
                pipeStart = Mathf.Min(pipeStart, hub.X);
            }
            else Gear(new Vector2(left - 2, bottom - 20), radius, 12, .15f);
            Gear(new Vector2(right + 2, bottom - 13), radius * .82f, 10, -.15f);
            Pipe(new Rect2(pipeStart, bottom - 21, right + 5 - pipeStart, 8));
            if (pinion is { } p) Gear(p, PinionRadius, PinionTeeth, pinionTurn);
            foreach (float x in new[] {left + gap * .25f, right - gap * .25f})
            {
                DrawRect(new Rect2(x - 3, bottom - 24, 6, 14), Hud.Outline);
                DrawRect(new Rect2(x - 2, bottom - 23, 4, 12), new Color("665440"));
                DrawLine(new Vector2(x - 1, bottom - 22), new Vector2(x - 1, bottom - 17), Hud.Brass);
            }
        }
    }

    private const float DialGearRadius = 34, DialGearAngle = Mathf.Pi * .25f;
    private const int DialGearTeeth = 14, PinionTeeth = 7;
    // Same tooth size as the big wheel, so the two mesh.
    private const float PinionRadius = DialGearRadius * PinionTeeth / DialGearTeeth;
    // Where a tooth and a gap sit within one tooth step of Gear's outline.
    private const float ToothCentre = .33f, GapCentre = .83f;

    // The point on the compass bezel, lower right, where the wheel's hub sits; null when the panel is not the compass.
    private Vector2? DialRim(Rect2 rect)
    {
        var minimap = Panels.OfType<Minimap>().FirstOrDefault(m => GodotObject.IsInstanceValid(m) && m.GetGlobalRect() == rect);
        if (minimap == null) return null;
        return rect.Position + minimap.DialCenter + Vector2.FromAngle(DialGearAngle) * minimap.DialRadius;
    }

    private void Gear(Vector2 centre, float radius, int teeth, float turn)
    {
        var outline = new List<Vector2>();
        float inner = radius * .8f;
        for (int t = 0; t < teeth; t++)
        {
            float a = Mathf.Tau * t / teeth + turn, step = Mathf.Tau / teeth;
            outline.Add(centre + Vector2.FromAngle(a) * inner);
            outline.Add(centre + Vector2.FromAngle(a + step * .18f) * radius);
            outline.Add(centre + Vector2.FromAngle(a + step * .48f) * radius);
            outline.Add(centre + Vector2.FromAngle(a + step * .66f) * inner);
        }
        Vector2[] points = outline.ToArray();
        DrawColoredPolygon(points.Select(p => p + new Vector2(0, 2)).ToArray(), new Color(0, 0, 0, .35f));
        DrawColoredPolygon(points, new Color("534334"));
        DrawPolyline(points.Append(points[0]).ToArray(), new Color("0b0c0c"), 1, true);
        DrawArc(centre, inner * .72f, 0, Mathf.Tau, 32, new Color("181717"), 3, true);
        DrawArc(centre, inner * .92f, Mathf.Pi * 1.1f, Mathf.Pi * 1.6f, 12, Hud.AccentBrass with { A = .5f }, 1.5f, true);
        DrawCircle(centre, radius * .22f, Hud.WornBrass.Darkened(.55f), antialiased: true);
        DrawCircle(centre, radius * .1f, Hud.AccentBrass.Darkened(.2f), antialiased: true);
    }

    private void Pipe(Rect2 rect)
    {
        DrawRect(rect.Grow(1), new Color("0b0c0c"));
        DrawRect(rect, Hud.WornBrass.Darkened(.2f));
        DrawRect(new Rect2(rect.Position.X, rect.Position.Y + 1, rect.Size.X, 2), Hud.AccentBrass with { A = .55f });
        DrawRect(new Rect2(rect.Position.X, rect.End.Y - 2, rect.Size.X, 2), Hud.WornBrass.Darkened(.55f));
        foreach (float x in new[] { rect.Position.X + 10, rect.End.X - 14 })
        {
            DrawRect(new Rect2(x - 1, rect.Position.Y - 3, 6, rect.Size.Y + 6), new Color("0b0c0c"));
            DrawRect(new Rect2(x, rect.Position.Y - 2, 4, rect.Size.Y + 4), Hud.WornBrass);
        }
    }
}
