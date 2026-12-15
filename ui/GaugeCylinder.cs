using Godot;

// A horizontal glass gauge between two brass end caps; liquid fills it from the left with the value.
// It stays a ProgressBar (Value, MaxValue) so callers and checks read it like any other bar.
public partial class GaugeCylinder : ProgressBar
{
    private Color _liquid = Hud.ActiveGlow;
    public Color Liquid { get => _liquid; set { if (_liquid != value) { _liquid = value; QueueRedraw(); } } }

    public override void _Ready()
    {
        ShowPercentage = false;
        AddThemeStyleboxOverride("background", new StyleBoxEmpty());
        AddThemeStyleboxOverride("fill", new StyleBoxEmpty());
        ValueChanged += _ => QueueRedraw();
    }

    public override void _Draw() =>
        DrawGauge(this, new Rect2(Vector2.Zero, Size), MaxValue > 0 ? (float)(Value / MaxValue) : 0, Liquid);

    // Also used to draw an empty gauge where the value is unknown (an opponent's experience).
    public static void DrawGauge(CanvasItem canvas, Rect2 rect, float ratio, Color? liquid)
    {
        const float cap = 5;
        float h = rect.Size.Y;
        var tube = new Rect2(rect.Position.X + cap - 1, rect.Position.Y + 1, rect.Size.X - cap * 2 + 2, h - 2);
        // Dark glass with a rim.
        canvas.DrawStyleBox(Round(new Color("121616"), new Color("4a4a42"), 1, tube.Size.Y / 2), tube);
        Rect2 inner = tube.Grow(-2);
        if (liquid is Color color && ratio > 0)
        {
            float width = Mathf.Max(inner.Size.Y, inner.Size.X * Mathf.Clamp(ratio, 0, 1));
            var body = new Rect2(inner.Position, new Vector2(width, inner.Size.Y));
            canvas.DrawStyleBox(Round(color.Darkened(.2f), color.Darkened(.2f), 0, body.Size.Y / 2), body);
            // Lit upper band, darker belly, and a bright meniscus at the surface.
            canvas.DrawRect(new Rect2(body.Position.X + 2, body.Position.Y + 1, body.Size.X - 4, Mathf.Max(1, body.Size.Y * .3f)),
                color.Lightened(.35f) with { A = .85f });
            canvas.DrawRect(new Rect2(body.Position.X + 2, body.End.Y - 1, body.Size.X - 4, 1), color.Darkened(.5f));
            if (ratio < 1) canvas.DrawRect(new Rect2(body.End.X - 2, body.Position.Y, 1, body.Size.Y), color.Lightened(.55f));
        }
        // Quarter marks etched on the glass, and the shine that sits on top of everything.
        for (int i = 1; i < 4; i++)
            canvas.DrawRect(new Rect2(inner.Position.X + inner.Size.X * i / 4f, inner.End.Y - 2, 1, 2), Hud.WornBrass with { A = .7f });
        canvas.DrawRect(new Rect2(tube.Position.X + tube.Size.Y / 2, tube.Position.Y + 2, tube.Size.X - tube.Size.Y, 1),
            new Color(1, 1, 1, .16f));
        // Brass end caps, a little taller than the glass, each with a bolt.
        foreach (float x in new[] { rect.Position.X, rect.End.X - cap })
        {
            var capRect = new Rect2(x, rect.Position.Y, cap, h);
            canvas.DrawStyleBox(Round(Hud.WornBrass, Hud.WornBrass.Darkened(.45f), 1, 1.5f), capRect);
            // Lit from above, with two machined rings around the cap.
            canvas.DrawRect(new Rect2(x + 1, rect.Position.Y + 1, cap - 2, h * .3f), Hud.AccentBrass with { A = .8f });
            canvas.DrawRect(new Rect2(x + 1, rect.Position.Y + h * .45f, cap - 2, 1), Hud.WornBrass.Darkened(.45f));
            canvas.DrawRect(new Rect2(x + 1, rect.Position.Y + h * .7f, cap - 2, 1), Hud.WornBrass.Darkened(.45f));
        }
    }

    private static StyleBoxFlat Round(Color fill, Color border, int borderWidth, float radius)
    {
        var style = new StyleBoxFlat
        {
            BgColor = fill, BorderColor = border, AntiAliasing = true,
            BorderWidthLeft = borderWidth, BorderWidthTop = borderWidth, BorderWidthRight = borderWidth, BorderWidthBottom = borderWidth
        };
        style.SetCornerRadiusAll(Mathf.RoundToInt(radius));
        return style;
    }
}
