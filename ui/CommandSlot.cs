using Godot;
using System;

// What a command costs, from the server: resources, the seconds it takes and, for barracks and workshop
// units, the workers who walk in and become the unit. Zero seconds means it is done at once.
public readonly record struct CommandTerms(long Wood, long Oil, double Seconds, int Workers = 0)
{
    // One line for checks and logs; the tooltip shows the same values as icons.
    public string Text => Seconds > 0
        ? Workers > 0 ? Lang.F("목재 {0:N0} · 기름 {1:N0} · 노동자 {2} · {3:0.##}초", Wood, Oil, Workers, Seconds) : Lang.F("목재 {0:N0} · 기름 {1:N0} · {2:0.##}초", Wood, Oil, Seconds)
        : Workers > 0 ? Lang.F("목재 {0:N0} · 기름 {1:N0} · 노동자 {2} · 즉시", Wood, Oil, Workers) : Lang.F("목재 {0:N0} · 기름 {1:N0} · 즉시", Wood, Oil);

    public string Time => Seconds > 0 ? Lang.F("{0:0.##}초", Seconds) : Lang.T("즉시");
}

// One command panel cell: a picture, its hotkey in the top-left corner and a short status (remaining seconds,
// research step) along the bottom. The name and the details are in the tooltip: the cost as icons, then a short
// list instead of a paragraph (Heading and Points), then other notes (Detail) and why it is locked (Warning).
public partial class CommandSlot : Button
{
    private static readonly Color DisabledTint = new(1, 1, 1, .56f);
    private static readonly Color TipText = Hud.Text, TipMuted = Hud.Muted, TipWarning = Hud.Warning;
    private readonly TextureRect _icon;
    private readonly Label _key, _status;

    public string CommandName { get; private set; } = "";
    public string Hotkey { get; private set; } = "";
    public bool ToolActive { get; set; }

    public override void _Draw()
    {
        if (ToolActive) DrawRect(new Rect2(Vector2.One, Size - Vector2.One * 2), Hud.BrassLight, false, 2);
    }

    public string Status { get; set; } = "";
    public string Detail { get; set; } = "";
    public CommandTerms? Terms { get; set; }
    public string Heading { get; set; } = "";
    public string[] Points { get; set; } = Array.Empty<string>();
    public string Warning { get; set; } = "";
    // One line for checks and logs, e.g. "공격(A)" or "공격력 연구(Q) 1단계 30초".
    public string Caption => CommandName + (Hotkey.Length > 0 ? $"({Hotkey})" : "") + (Status.Length > 0 ? " " + Status : "");
    private string Title => CommandName + (Hotkey.Length > 0 ? $" ({Hotkey})" : "") + (Status.Length > 0 ? $" · {Status}" : "");

    public CommandSlot()
    {
        // Where the mouse last moved over this slot, in viewport coordinates, while it is still on it.
        GuiInput += input => { if (input is InputEventMouseMotion motion) _hoverAt = motion.GlobalPosition; };
        MouseExited += () => _hoverAt = null;
        _icon = new TextureRect
        {
            Name = "Icon", ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(_icon);
        _icon.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _icon.OffsetLeft = _icon.OffsetTop = 4;
        _icon.OffsetRight = _icon.OffsetBottom = -4;
        _key = new Label { Name = "Key", MouseFilter = MouseFilterEnum.Ignore, Position = new Vector2(4, 1) };
        Hud.Paint(_key, Hud.CaptionSize, Hud.BrassLight, outline: true);
        AddChild(_key);
        _status = new Label
        {
            Name = "Status", MouseFilter = MouseFilterEnum.Ignore, HorizontalAlignment = HorizontalAlignment.Center,
            Visible = false
        };
        Hud.Paint(_status, Hud.CaptionSize, Hud.Text);
        _status.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = Hud.IronDeep with { A = .82f } });
        AddChild(_status);
        _status.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        _status.OffsetLeft = 1;
        _status.OffsetRight = -1;
        _status.OffsetTop = -16;
        _status.OffsetBottom = -1;
    }

    // An empty name clears the cell and disables it; callers enable it again once its command is allowed.
    public void Set(string name, string hotkey = "", Texture2D icon = null)
    {
        CommandName = name;
        Hotkey = name.Length > 0 ? hotkey : "";
        _icon.Texture = name.Length > 0 ? icon : null;
        ToolActive = false;
        Status = Detail = Heading = Warning = "";
        Terms = null;
        Points = Array.Empty<string>();
        Disabled = name.Length == 0;
    }

    public void Paint()
    {
        _icon.SelfModulate = Disabled ? DisabledTint : Colors.White;
        _key.Text = Hotkey;
        _key.Visible = Hotkey.Length > 0;
        _status.Text = Status;
        _status.Visible = Status.Length > 0;
        if (CommandName.Length == 0)
        {
            SetTooltip("");
            return;
        }
        string text = Title;
        if (Terms is CommandTerms terms) text += "\n" + terms.Text;
        if (Heading.Length > 0) text += "\n" + Heading;
        foreach (string point in Points) text += "\n• " + point;
        if (Detail.Length > 0) text += "\n" + Detail;
        if (Warning.Length > 0) text += "\n" + Warning;
        SetTooltip(text);
    }

    private Vector2? _hoverAt;
    private static bool _stillMotionQueued;

    // Godot reads a shown tooltip again only when the mouse moves, so a slot that changed under a still
    // mouse (the panel switched after the selected workshop fell) kept the old command's tooltip over the
    // cell. A motion event at the same spot, after this input is done, makes the viewport read it again:
    // an empty slot closes it, a changed one redraws it (the project's tooltip delay is 0).
    private void SetTooltip(string text)
    {
        if (TooltipText == text) return;
        TooltipText = text;
        if (_stillMotionQueued || _hoverAt is not Vector2 at || !IsVisibleInTree()) return;
        _stillMotionQueued = true;
        Viewport viewport = GetViewport();
        Callable.From(() => PushStillMotion(viewport, at)).CallDeferred();
    }

    private static void PushStillMotion(Viewport viewport, Vector2 at)
    {
        _stillMotionQueued = false;
        if (!GodotObject.IsInstanceValid(viewport)) return;
        using var motion = new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = Input.GetMouseButtonMask() };
        viewport.PushInput(motion, true);
    }

    // Commands with a cost or a short list get the laid-out tooltip; the rest keep the plain one.
    public override GodotObject _MakeCustomTooltip(string forText)
    {
        if (Terms == null && Points.Length == 0) return null;
        var box = new VBoxContainer { Name = "CommandTooltip" };
        box.AddThemeConstantOverride("separation", 4);
        box.AddChild(TipLine(Title, Hud.TitleSize, Hud.BrassLight));
        if (Terms is CommandTerms terms) box.AddChild(TermsRow(terms));
        if (Heading.Length > 0) box.AddChild(TipLine(Heading, Hud.BodySize, TipMuted));
        foreach (string point in Points) box.AddChild(TipLine("• " + point, Hud.BodySize, TipText));
        if (Detail.Length > 0) box.AddChild(TipLine(Detail, Hud.CaptionSize + 1, TipMuted));
        if (Warning.Length > 0) box.AddChild(TipLine(Warning, Hud.BodySize, TipWarning));
        return box;
    }

    private static Label TipLine(string text, int size, Color color)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    // Wood and oil only when the command needs them, then supply for units, then the seconds it takes.
    private static HBoxContainer TermsRow(CommandTerms terms)
    {
        var row = new HBoxContainer { Name = "Terms" };
        row.AddThemeConstantOverride("separation", 10);
        void Add(string icon, string value)
        {
            var item = new HBoxContainer { Name = icon };
            item.AddThemeConstantOverride("separation", 3);
            item.AddChild(new TextureRect
            {
                Texture = GD.Load<Texture2D>($"res://ui/icons/{icon}.svg"), CustomMinimumSize = new Vector2(22, 20),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
            });
            item.AddChild(TipLine(value, Hud.BodySize, TipText));
            row.AddChild(item);
        }
        if (terms.Wood > 0) Add("wood", terms.Wood.ToString("N0", System.Globalization.CultureInfo.InvariantCulture));
        if (terms.Oil > 0) Add("oil", terms.Oil.ToString("N0", System.Globalization.CultureInfo.InvariantCulture));
        if (terms.Workers > 0) Add("population", Lang.F("노동자 {0}", terms.Workers));
        Add("time", terms.Time);
        return row;
    }
}
