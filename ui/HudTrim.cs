using Godot;
using System.Collections.Generic;
using System.Linq;

// Brass pipes and gears filling the gaps between the bottom panels (minimap, selection, commands),
// drawn behind them so the separate plates still read as one machine. Decoration only: no input.
public partial class HudTrim : Control
{
    public Control[] Panels { get; set; } = System.Array.Empty<Control>();
    private readonly List<Rect2> _shown = new();

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Process(double delta)
    {
        List<Rect2> rects = BottomPanels();
        if (rects.SequenceEqual(_shown)) return;
        _shown.Clear();
        _shown.AddRange(rects);
        QueueRedraw();
    }

    private List<Rect2> BottomPanels()
    {
        float bottom = GetViewportRect().Size.Y;
        return Panels.Where(panel => GodotObject.IsInstanceValid(panel) && panel.IsVisibleInTree())
            .Select(panel => panel.GetGlobalRect()).Where(rect => rect.End.Y > bottom - 16)
            .OrderBy(rect => rect.Position.X).ToList();
    }

    public override void _Draw()
    {
        float bottom = GetViewportRect().Size.Y;
        for (int i = 0; i + 1 < _shown.Count; i++)
        {
            float left = _shown[i].End.X, right = _shown[i + 1].Position.X, gap = right - left;
            if (gap < 16) continue;
            float radius = Mathf.Clamp(gap * .36f, 10, 30);
            // A narrow gap holds one pair of gears; a wide one (big screens) a pair beside each panel.
            if (gap <= 140) GearPair(new Vector2(left + gap * .5f - radius * .25f, bottom - radius - 8), radius, i % 2 == 0);
            else
            {
                GearPair(new Vector2(left + radius + 4, bottom - radius - 8), radius, true);
                GearPair(new Vector2(right - radius * 1.9f, bottom - radius - 8), radius, false);
            }
            Pipe(new Rect2(left - 6, bottom - 22, gap + 12, 8));
        }
    }

    private void GearPair(Vector2 big, float radius, bool flip)
    {
        Gear(big, radius, 12, flip ? .1f : -.1f);
        float small = radius * .58f;
        Vector2 meshed = big + new Vector2(.72f, -.69f).Normalized() * (radius + small - 3);
        Gear(meshed, small, 8, .35f);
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
        DrawColoredPolygon(points, Hud.WornBrass.Darkened(.25f));
        DrawPolyline(points.Append(points[0]).ToArray(), new Color("0b0c0c"), 1, true);
        DrawArc(centre, inner * .72f, 0, Mathf.Tau, 32, Hud.WornBrass.Darkened(.5f), 2, true);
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
