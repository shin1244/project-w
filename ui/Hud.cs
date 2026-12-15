using Godot;

// One look for every in-match panel, matching the lobby (docs/art-direction.md, docs/hud-style.md):
// sooty iron plates, a thin brass band on top, brass for headings and focus, furnace ember only for warnings.
// Readability colors (health, mana, team) stay as they are; everything else comes from here.
public static class Hud
{
    // The cast-iron and brass palette (docs/hud-style.md): cast-iron backing, metal panels raised from it,
    // worn brass for frames and bands, bright brass for headings, and a warm glow for whatever is switched on.
    public static readonly Color CastIron = new("191b1b"), MetalPanel = new("292b29"), WornBrass = new("806746"),
        AccentBrass = new("d1aa68"), ActiveGlow = new("e6bc70"), BodyText = new("d6d1c4"), SecondaryText = new("99978f");
    // Iron: panel plates from deepest (tracks, empty cells) to raised (buttons).
    public static readonly Color Iron = CastIron with { A = .95f }, IronDeep = new("101111"), IronRaised = MetalPanel,
        IronHover = new("353733"), Edge = new("41403a"), EdgeFaint = new("262826");
    public static readonly Color Brass = AccentBrass, BrassLight = ActiveGlow, BrassDim = WornBrass;
    public static readonly Color Ember = new("ea7b3c");
    // Text: body, secondary and disabled. Outline keeps labels readable over the map.
    public static readonly Color Text = BodyText, Muted = SecondaryText, Faint = new("6c6a64"),
        Outline = new("0c0d0d");
    public static readonly Color Good = new("8fc97a"), Warning = new("f0a35e"), Bad = new("e96860");
    public static readonly Color Health = new("64cf79"), HealthLow = new("edbf55"), HealthCritical = new("e96860");
    public static readonly Color Mana = new("539fe0"), Experience = WornBrass.Lightened(.15f), Progress = AccentBrass;

    // Three text sizes so panels read the same: headings, body, captions.
    public const int TitleSize = 15, BodySize = 13, CaptionSize = 11;

    public static Color HealthColor(float ratio) => ratio > .5f ? Health : ratio > .25f ? HealthLow : HealthCritical;

    // A panel plate. The brass band sits on top unless the plate hangs from the top of the screen.
    public static HudFrame Frame(int margin = 8, bool bandOnTop = true) => new()
    {
        Fill = Iron, Border = Outline, Band = BandColor, BandOnTop = bandOnTop, Margin = margin
    };

    // Nine-slice casting keeps the fasteners round as the panel grows.
    public static StyleBoxTexture Casting(int margin)
    {
        var plate = new StyleBoxTexture { Texture = GD.Load<Texture2D>("res://ui/hud/plate.svg") };
        plate.SetTextureMarginAll(21);
        plate.SetContentMarginAll(margin);
        return plate;
    }

    // Buttons and cells inside a panel. Square corners: riveted plates, not soft cards.
    public static StyleBoxFlat Cell(Color background, Color border, int margin = 4)
    {
        var style = new StyleBoxFlat
        {
            BgColor = background, BorderColor = border,
            BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 2, CornerRadiusTopRight = 2, CornerRadiusBottomLeft = 2, CornerRadiusBottomRight = 2
        };
        style.SetContentMarginAll(margin);
        return style;
    }

    public static StyleBoxFlat CellNormal(int margin = 4) => Cell(IronRaised, Edge, margin);
    public static StyleBoxFlat CellHover(int margin = 4) => Cell(IronHover, BrassDim, margin);
    public static StyleBoxFlat CellPressed(int margin = 4) => Cell(new Color("352e21"), Brass, margin);
    public static StyleBoxFlat CellDisabled(int margin = 4) => Cell(IronDeep, EdgeFaint, margin);
    public static StyleBoxFlat CellActive(int margin = 4) => Cell(new Color("2b2820"), BrassLight, margin);

    // Tabs sitting on top of a bottom panel (production pages, command/production, zone tools):
    // one design language for all of them. The open tab is warm iron with a thick brass underline
    // where it meets the panel; closed tabs sink into deep iron with muted text.
    // A caller may keep its own ink (the zone tools' ground colors); it is muted while closed.
    public static void ApplyTab(Button button, bool active, Color? ink = null, bool page = false)
    {
        Color text = ink ?? (active ? BrassLight : Muted);
        if (ink is Color own && !active) text = own.Darkened(.35f);
        if (page) text = active ? BrassLight : Text;
        button.AddThemeStyleboxOverride("normal", TabStyle(active, page: page));
        button.AddThemeStyleboxOverride("hover", TabStyle(active, hover: true, page: page));
        button.AddThemeStyleboxOverride("pressed", TabStyle(true, page: page));
        button.AddThemeStyleboxOverride("focus", TabStyle(active, page: page));
        button.AddThemeColorOverride("font_color", text);
        button.AddThemeColorOverride("font_hover_color", ink is Color hoverInk ? hoverInk.Lightened(.2f) : BrassLight);
        button.AddThemeColorOverride("font_pressed_color", ink is Color pressedInk ? pressedInk.Lightened(.25f) : BrassLight);
        button.AddThemeColorOverride("font_focus_color", text);
    }

    private static StyleBoxFlat TabStyle(bool active, bool hover = false, bool page = false)
    {
        var style = new StyleBoxFlat
        {
            BgColor = active ? new Color("2f2b21") : hover ? IronHover : new Color("141515e6"),
            BorderColor = active ? BrassLight : hover ? BrassDim : EdgeFaint,
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1,
            BorderWidthBottom = active ? 2 : 1,
            CornerRadiusTopLeft = 2, CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 0, CornerRadiusBottomRight = 0
        };
        style.ContentMarginLeft = style.ContentMarginRight = 6;
        style.ContentMarginTop = page ? 10 : 2;
        style.ContentMarginBottom = active ? 1 : 2;
        if (page)
        {
            style.BgColor = new Color(active ? "5b462b" : hover ? "484033" : "302b24");
            style.BorderColor = active ? BrassLight : hover ? Brass : new Color("766248");
            style.CornerRadiusTopLeft = style.CornerRadiusTopRight = 5;
            style.ShadowSize = 2;
            style.ShadowColor = new Color("101010");
            style.ContentMarginLeft = style.ContentMarginRight = 2;
        }
        return style;
    }

    // A bar's empty track and its fill.
    public static StyleBoxFlat Track() => Cell(IronDeep, EdgeFaint, 0);
    public static StyleBoxFlat Fill(Color color)
    {
        var style = Cell(color, color, 0);
        style.BorderWidthLeft = style.BorderWidthTop = style.BorderWidthRight = style.BorderWidthBottom = 0;
        return style;
    }

    public static void Paint(Label label, int size, Color color, bool outline = false)
    {
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        if (!outline) return;
        label.AddThemeColorOverride("font_outline_color", Outline);
        label.AddThemeConstantOverride("outline_size", 4);
    }

    public static Label NewLabel(string text, int size, Color color, bool outline = false)
    {
        var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        Paint(label, size, color, outline);
        return label;
    }

    private static readonly Color BandColor = WornBrass;
}

// Iron plate with a brass band on one long edge. Large plates carry Art Deco trim in the spirit of
// Victoria 3's gilt frames: a fine brass rule just inside the edge and stepped brass corners with a
// small diamond. Small plates, where trim would crowd the content, keep a rivet in each corner.
// StyleBoxFlat has one border color, so the band, trim and rivets need their own drawing.
public partial class HudFrame : StyleBox
{
    private Color _fill = Hud.Iron, _border = Hud.Edge, _band = Hud.Brass;
    public Color Fill { get => _fill; set { if (_fill != value) { _fill = value; EmitChanged(); } } }
    public Color Border { get => _border; set { if (_border != value) { _border = value; EmitChanged(); } } }
    // Panels that report a state (the tribute countdown) recolor the band.
    public Color Band { get => _band; set { if (_band != value) { _band = value; EmitChanged(); } } }
    public bool BandOnTop { get; set; } = true;

    public int Margin
    {
        set
        {
            ContentMarginLeft = ContentMarginRight = value;
            ContentMarginTop = value + (BandOnTop ? 2 : 0);
            ContentMarginBottom = value + (BandOnTop ? 0 : 2);
        }
    }

    public override void _Draw(Rid canvasItem, Rect2 rect)
    {
        RenderingServer.CanvasItemAddRect(canvasItem, rect, Fill);
        bool deco = rect.Size.X >= DecoMinSize.X && rect.Size.Y >= DecoMinSize.Y;
        // Large plates sit in a cast metal rim, lit from above, between the outline and the brass rule.
        if (deco) Bevel(canvasItem, rect.Grow(-1), 2);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(rect.Position, new Vector2(rect.Size.X, 1)), Border);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(rect.Position + new Vector2(0, rect.Size.Y - 1), new Vector2(rect.Size.X, 1)), Border);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(rect.Position, new Vector2(1, rect.Size.Y)), Border);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(rect.Position + new Vector2(rect.Size.X - 1, 0), new Vector2(1, rect.Size.Y)), Border);
        float bandY = BandOnTop ? rect.Position.Y : rect.End.Y - 2;
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(rect.Position.X, bandY, rect.Size.X, 2), Band);
        if (rect.Size.X < 24 || rect.Size.Y < 24) return;
        if (deco)
        {
            DrawDeco(canvasItem, rect);
            return;
        }
        var rivet = new Vector2(3, 3);
        Color rivetColor = Band.Darkened(.25f);
        foreach (Vector2 corner in new[]
        {
            rect.Position + new Vector2(4, 6), rect.Position + new Vector2(rect.Size.X - 7, 6),
            rect.Position + new Vector2(4, rect.Size.Y - 9), rect.Position + new Vector2(rect.Size.X - 7, rect.Size.Y - 9)
        })
            RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(corner, rivet), rivetColor);
    }

    private static readonly Vector2 DecoMinSize = new(80, 48);
    private const float DecoInset = 3, DecoOuterArm = 18, DecoInnerArm = 10;

    // All trim stays in the outer few pixels, inside the content margin.
    private void DrawDeco(Rid canvasItem, Rect2 rect)
    {
        Rect2 inner = rect.Grow(-DecoInset);
        var rule = new Color(Band, .8f);
        Color bright = Band.Lightened(.22f);
        var step = new Color(Band, .8f);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(inner.Position, new Vector2(inner.Size.X, 1)), rule);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(inner.Position.X, inner.End.Y - 1, inner.Size.X, 1), rule);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(inner.Position, new Vector2(1, inner.Size.Y)), rule);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(inner.End.X - 1, inner.Position.Y, 1, inner.Size.Y), rule);
        foreach (Vector2 sign in new[] { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(-1, -1) })
        {
            // The corner pixel of the inner rule, and the directions pointing into the plate.
            var corner = new Vector2(sign.X > 0 ? inner.Position.X : inner.End.X - 1, sign.Y > 0 ? inner.Position.Y : inner.End.Y - 1);
            Arm(canvasItem, corner, sign, DecoOuterArm, bright);
            Arm(canvasItem, corner + sign * 2, sign, DecoInnerArm, step);
            Vector2 centre = corner + sign * 4.5f + new Vector2(.5f, .5f);
            RenderingServer.CanvasItemAddPolygon(canvasItem,
                new[] { centre + new Vector2(0, -1.6f), centre + new Vector2(1.6f, 0), centre + new Vector2(0, 1.6f), centre + new Vector2(-1.6f, 0) },
                new[] { bright });
        }
    }

    // A rim of the given width: light along the top and left, shadowed along the bottom and right.
    public static void Bevel(Rid canvasItem, Rect2 rect, float width)
    {
        Color lit = Hud.MetalPanel.Lightened(.14f), shade = Hud.MetalPanel.Darkened(.3f);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(rect.Position, new Vector2(rect.Size.X, width)), lit);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(rect.Position, new Vector2(width, rect.Size.Y)), lit);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(rect.Position.X, rect.End.Y - width, rect.Size.X, width), shade);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(rect.End.X - width, rect.Position.Y + width, width, rect.Size.Y - width), shade);
    }

    // An L of 1px lines from a corner pixel, running length pixels along each edge into the plate.
    private static void Arm(Rid canvasItem, Vector2 corner, Vector2 sign, float length, Color color)
    {
        float x = sign.X > 0 ? corner.X : corner.X - length + 1;
        float y = sign.Y > 0 ? corner.Y : corner.Y - length + 1;
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(x, corner.Y, length, 1), color);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(corner.X, y, 1, length), color);
    }
}

// A cast metal cell for command buttons and small frames: a dark outline, a rim lit from above,
// and a brass edge inside it. Flat cells (empty slots) skip the rim.
public partial class HudCell : StyleBox
{
    public Color Fill { get; set; } = Hud.MetalPanel;
    public Color Border { get; set; } = Hud.WornBrass;
    public bool Raised { get; set; } = true;

    public static HudCell Make(Color fill, Color border, bool raised = true, int margin = 4)
    {
        var cell = new HudCell { Fill = fill, Border = border, Raised = raised };
        cell.ContentMarginLeft = cell.ContentMarginTop = cell.ContentMarginRight = cell.ContentMarginBottom = margin;
        return cell;
    }

    public override void _Draw(Rid canvasItem, Rect2 rect)
    {
        RenderingServer.CanvasItemAddRect(canvasItem, rect, Hud.Outline);
        Rect2 inner = rect.Grow(-1);
        RenderingServer.CanvasItemAddRect(canvasItem, inner, Fill);
        if (Raised) HudFrame.Bevel(canvasItem, inner, 1);
        Rect2 edge = inner.Grow(Raised ? -1 : 0);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(edge.Position, new Vector2(edge.Size.X, 1)), Border);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(edge.Position.X, edge.End.Y - 1, edge.Size.X, 1), Border);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(edge.Position, new Vector2(1, edge.Size.Y)), Border);
        RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(edge.End.X - 1, edge.Position.Y, 1, edge.Size.Y), Border);
        if (Raised && edge.Size.X > 36)
        {
            foreach (var p in new[] { edge.Position + new Vector2(edge.Size.X - 5, 3),
                                       edge.Position + new Vector2(3, edge.Size.Y - 5) })
            {
                RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(p - Vector2.One, Vector2.One * 4), Hud.Outline);
                RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(p, Vector2.One * 2), Hud.WornBrass);
            }
        }
        // A soft sheen across the upper half of a raised plate.
        if (Raised)
            RenderingServer.CanvasItemAddRect(canvasItem, new Rect2(edge.Position.X + 1, edge.Position.Y + 1, edge.Size.X - 2, edge.Size.Y * .4f),
                new Color(1, 1, 1, .035f));
    }
}
