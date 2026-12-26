using Godot;

// The lobby screens' settings: a header button opens a card over the screen with the interface
// language, the fullscreen, camera shake, block graphics and sharp rendering switches on the left, and the sound volumes, the edge scrolling speed and the keys of the commander's production pages on the right. A change applies at once and Settings keeps it in user://settings.cfg (docs/settings.md).
public partial class SettingsPanel : Control
{
    private Settings _settings;
    private Button _open, _close;
    private Label _title, _languageCaption;
    private OptionButton _language;
    private CheckButton _fullscreen, _shake, _blocks, _sharp;
    private Label _soundCaption, _edgeCaption, _edgeValue;
    private VolumeSliders _volumes;
    private HSlider _edgeSpeed;
    private Label _keysCaption, _keysHint;
    private Button _keysReset;
    private readonly Button[] _pageKeys = new Button[4];
    private int? _capturing; // The page waiting for its new key.

    public Button OpenButton => _open;
    public OptionButton LanguagePicker => _language;
    public CheckButton FullscreenToggle => _fullscreen;
    public CheckButton CameraShakeToggle => _shake;
    public CheckButton BlockLookToggle => _blocks;
    public CheckButton SharpRenderToggle => _sharp;
    public VolumeSliders Volumes => _volumes;
    public HSlider EdgeScrollSlider => _edgeSpeed;
    public Button PageKeyButton(int page) => _pageKeys[page];
    public Button PageKeyReset => _keysReset;

    // Adds the button to the screen's header and the hidden panel over the whole screen.
    public static SettingsPanel Attach(Control screen)
    {
        var panel = new SettingsPanel { Name = "SettingsPanel", Visible = false };
        panel._open = new Button { Name = "SettingsButton", ThemeTypeVariation = "SecondaryButton", CustomMinimumSize = new Vector2(0, 30) };
        panel._open.AddThemeFontSizeOverride("font_size", 14);
        panel._open.Pressed += panel.Open;
        var header = screen.GetNode<HBoxContainer>("Header/Row");
        header.AddThemeConstantOverride("separation", 14);
        header.AddChild(panel._open);
        panel.Build(screen.GetNode<PanelContainer>("Center/Card").GetThemeStylebox("panel"));
        screen.AddChild(panel);
        return panel;
    }

    private void Build(StyleBox card)
    {
        _settings = Settings.Instance;
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var shade = new ColorRect { Color = new Color(0.02f, 0.024f, 0.027f, 0.72f) };
        shade.SetAnchorsPreset(LayoutPreset.FullRect);
        shade.GuiInput += input => { if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Close(); };
        AddChild(shade);
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);
        var frame = new PanelContainer { CustomMinimumSize = new Vector2(880, 0) };
        // The screen's card, made opaque so the card under it does not show through.
        if (card.Duplicate() is StyleBoxFlat opaque) { opaque.BgColor = opaque.BgColor with { A = 1 }; card = opaque; }
        frame.AddThemeStyleboxOverride("panel", card);
        center.AddChild(frame);
        var body = Column();
        frame.AddChild(body);
        _title = new Label();
        _title.AddThemeFontSizeOverride("font_size", 26);
        body.AddChild(_title);
        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 36);
        body.AddChild(columns);
        var content = Column();
        columns.AddChild(content);
        _languageCaption = LobbyPalette.Caption("", 14, LobbyPalette.Brass);
        content.AddChild(_languageCaption);
        _language = new OptionButton { ThemeTypeVariation = "SecondaryButton", CustomMinimumSize = new Vector2(0, 38) };
        foreach (var (_, name) in Lang.Supported) _language.AddItem(name);
        _language.ItemSelected += index => _settings?.SetLanguage(Lang.Supported[(int)index].Code);
        content.AddChild(_language);
        _fullscreen = new CheckButton { ThemeTypeVariation = "SecondaryButton", CustomMinimumSize = new Vector2(0, 38) };
        _fullscreen.AddThemeFontSizeOverride("font_size", 15);
        _fullscreen.Toggled += enabled => _settings?.SetFullscreen(enabled);
        content.AddChild(_fullscreen);
        _shake = new CheckButton { ThemeTypeVariation = "SecondaryButton", CustomMinimumSize = new Vector2(0, 38) };
        _shake.AddThemeFontSizeOverride("font_size", 15);
        _shake.Toggled += enabled => _settings?.SetCameraShake(enabled);
        content.AddChild(_shake);
        _blocks = new CheckButton { ThemeTypeVariation = "SecondaryButton", CustomMinimumSize = new Vector2(0, 38) };
        _blocks.AddThemeFontSizeOverride("font_size", 15);
        _blocks.Toggled += enabled => _settings?.SetBlockLook(enabled);
        content.AddChild(_blocks);
        _sharp = new CheckButton { ThemeTypeVariation = "SecondaryButton", CustomMinimumSize = new Vector2(0, 38) };
        _sharp.AddThemeFontSizeOverride("font_size", 15);
        _sharp.Toggled += enabled => _settings?.SetSharpRender(enabled);
        content.AddChild(_sharp);
        content = Column();
        columns.AddChild(content);
        _soundCaption = LobbyPalette.Caption("", 14, LobbyPalette.Brass);
        content.AddChild(_soundCaption);
        _volumes = new VolumeSliders();
        content.AddChild(_volumes);
        _edgeCaption = LobbyPalette.Caption("", 14, LobbyPalette.Brass);
        content.AddChild(_edgeCaption);
        var edgeRow = new HBoxContainer();
        edgeRow.AddThemeConstantOverride("separation", 12);
        _edgeSpeed = new HSlider
        {
            MinValue = Settings.EdgeScrollMin, MaxValue = Settings.EdgeScrollMax, Step = 0.1,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(0, 24)
        };
        _edgeSpeed.ValueChanged += value => { _settings?.SetEdgeScrollSpeed((float)value); ShowEdgeValue(); };
        edgeRow.AddChild(_edgeSpeed);
        _edgeValue = new Label { CustomMinimumSize = new Vector2(52, 0), HorizontalAlignment = HorizontalAlignment.Right };
        _edgeValue.AddThemeFontSizeOverride("font_size", 15);
        edgeRow.AddChild(_edgeValue);
        content.AddChild(edgeRow);
        BuildPageKeys(content);
        body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        _close = new Button { CustomMinimumSize = new Vector2(0, 42) };
        _close.Pressed += Close;
        body.AddChild(_close);
    }

    private static VBoxContainer Column()
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 12);
        return column;
    }

    // One button per production page: press it, then the new key. The line under them says what to do or what was refused.
    private void BuildPageKeys(VBoxContainer content)
    {
        var head = new HBoxContainer();
        _keysCaption = LobbyPalette.Caption("", 14, LobbyPalette.Brass);
        _keysCaption.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(_keysCaption);
        _keysReset = new Button { Name = "PageKeyReset", ThemeTypeVariation = "SecondaryButton" };
        _keysReset.AddThemeFontSizeOverride("font_size", 12);
        _keysReset.Pressed += () => { _settings?.ResetPageKeys(); StopCapture(); };
        head.AddChild(_keysReset);
        content.AddChild(head);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        for (int i = 0; i < _pageKeys.Length; i++)
        {
            int page = i;
            var button = new Button
            {
                Name = $"PageKey{page + 1}", ThemeTypeVariation = "SecondaryButton", ClipText = true,
                CustomMinimumSize = new Vector2(0, 46), SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            button.AddThemeFontSizeOverride("font_size", 12);
            button.Pressed += () => { _capturing = page; ShowPageKeys(); };
            row.AddChild(button);
            _pageKeys[i] = button;
        }
        content.AddChild(row);
        _keysHint = LobbyPalette.Caption("", 12);
        content.AddChild(_keysHint);
    }

    private void StopCapture()
    {
        _capturing = null;
        ShowPageKeys();
    }

    private void ShowPageKeys(string refused = null)
    {
        string[] names = { Lang.T("생산"), Lang.T("건물"), Lang.T("업그레이드"), Lang.T("구역") };
        for (int page = 0; page < _pageKeys.Length; page++)
        {
            _pageKeys[page].TooltipText = Settings.PageKey(page).ToString(); // A long one is cut on the button.
            _pageKeys[page].Text = $"{names[page]}\n{(_capturing == page ? "…" : Settings.PageKey(page))}";
        }
        _keysHint.Text = refused ?? (_capturing != null ? Lang.T("새 키를 누르세요 (Esc 취소)") : Lang.T("칸을 누른 뒤 쓸 키를 누르세요"));
        _keysHint.AddThemeColorOverride("font_color", refused != null ? LobbyPalette.Ember : _capturing != null ? LobbyPalette.BrassLight : LobbyPalette.Muted);
    }

    // Read before the focused button, which would take Space and Enter as a press.
    public override void _Input(InputEvent input)
    {
        if (_capturing is not int page || !IsVisibleInTree()) return;
        if (input is InputEventMouseButton { Pressed: true }) { StopCapture(); return; }
        if (input is not InputEventKey { Pressed: true } key) return;
        GetViewport().SetInputAsHandled();
        var shortcut = Shortcut.From(key);
        if (key.Echo || Shortcut.IsModifier(shortcut.Key)) return;
        if (shortcut.Key == Key.Escape) StopCapture();
        else if (!key.MetaPressed && _settings?.SetPageKey(page, shortcut) == true) StopCapture();
        else ShowPageKeys(Lang.F("{0}: 경기에서 이미 쓰는 키입니다", shortcut));
    }

    public override void _Ready()
    {
        if (_settings != null) { _settings.LanguageChanged += ApplyText; _settings.FullscreenChanged += ShowFullscreen; }
        ApplyText();
    }

    public override void _ExitTree()
    {
        if (_settings == null) return;
        _settings.LanguageChanged -= ApplyText;
        _settings.FullscreenChanged -= ShowFullscreen;
    }

    private void ShowFullscreen() => _fullscreen.SetPressedNoSignal(_settings?.Fullscreen ?? false);

    private void ApplyText()
    {
        _open.Text = Lang.T("설정");
        _title.Text = Lang.T("설정");
        _languageCaption.Text = Lang.T("언어");
        _fullscreen.Text = Lang.T("전체 화면 (Alt+Enter)");
        _shake.Text = Lang.T("화면 흔들림");
        _blocks.Text = Lang.T("블록 그래픽");
        _sharp.Text = Lang.T("선명한 화면");
        _soundCaption.Text = Lang.T("소리 크기");
        _volumes.ApplyText();
        _edgeCaption.Text = Lang.T("화면 가장자리 스크롤 속도");
        _keysCaption.Text = Lang.T("지휘관 생산 패널 단축키");
        _keysReset.Text = Lang.T("기본값");
        ShowPageKeys();
        _close.Text = Lang.T("닫기");
    }

    public void Open()
    {
        int language = System.Array.FindIndex(Lang.Supported, l => l.Code == (_settings?.Language ?? Lang.Default));
        _language.Select(language);
        ShowFullscreen();
        _shake.SetPressedNoSignal(_settings?.CameraShake ?? true);
        _blocks.SetPressedNoSignal(_settings?.BlockLook ?? false);
        _sharp.SetPressedNoSignal(_settings?.SharpRender ?? true);
        _edgeSpeed.SetValueNoSignal(_settings?.EdgeScrollSpeed ?? 1f);
        ShowEdgeValue();
        _volumes.ShowSaved();
        StopCapture();
        Show();
        _close.GrabFocus();
    }

    private void ShowEdgeValue() => _edgeValue.Text = $"{_edgeSpeed.Value:0.0}x";

    public void Close()
    {
        StopCapture();
        Hide();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!Visible || !input.IsActionPressed("ui_cancel")) return;
        GetViewport().SetInputAsHandled();
        Close();
    }
}
