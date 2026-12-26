using Godot;
using System;
using System.Linq;

// The player's own preferences, kept in user://settings.cfg across restarts: the interface
// language, camera shake, block graphics, sharp rendering, fullscreen, sound volumes, edge scrolling speed and production page keys the lobby's settings panel picks, and which first-match guides are done. A first run is in English, whatever the system
// language (docs/settings.md). Autoloaded first, so the other autoloads already see the chosen
// language.
public partial class Settings : Node
{
    public const string DefaultPath = "user://settings.cfg";

    public static Settings Instance { get; private set; }
    public event Action LanguageChanged;
    // Fullscreen changed (also by Alt+Enter), so an open settings panel can show it.
    public event Action FullscreenChanged;
    public string Language { get; private set; } = Lang.Default;
    // Short camera jolts for heavy blows (visuals/CameraShake.cs). On by default.
    public bool CameraShake { get; private set; } = true;
    // Read by presentation code that has no reference to the autoload; true when there is none (checks, previews).
    public static bool CameraShakeEnabled => Instance?.CameraShake ?? true;
    // Block graphics (visuals/BlockLook.cs): match models and ground drawn as blocks. Off by default;
    // the next match picks up a change. Saved as block_graphics: the old block_look key was written
    // while blocks were the default, so it is ignored and everyone starts with smooth models once.
    public bool BlockLook { get; private set; }
    // Sharp rendering: the 3D scene is drawn at 1.5x and scaled down, which smooths the stair-steps
    // MSAA leaves on thin parts and metal highlights. On by default; off draws at 1x for slower GPUs.
    public bool SharpRender { get; private set; } = true;
    public const float SharpRenderScale = 1.5f;
    // Fullscreen: the window covers the screen it is on (borderless, so Alt+Tab is quick). Off by
    // default; Alt+Enter toggles it anywhere and saves the choice like the settings panel does.
    public bool Fullscreen { get; private set; }
    // Edge scrolling speed: how fast the match camera pans when the mouse is at the screen edge, as a
    // multiple of ArenaCamera.gd's pan_speed. The next match picks up a change.
    public float EdgeScrollSpeed { get; private set; } = 1f;
    public const float EdgeScrollMin = 0.5f, EdgeScrollMax = 2.5f;
    // Read by Main when a match starts; 1 when there is no autoload (checks, previews).
    public static float EdgeScrollSpeedNow => Instance?.EdgeScrollSpeed ?? 1f;

    // How loud each sound bus (default_bus_layout.tres) plays, from 0 (silent) to 1 (as mixed, the
    // default). A change is heard at once, in the lobby and in a match alike.
    public static readonly string[] VolumeBuses = { Sfx.MasterBus, Sfx.WorldBus, Sfx.AlertBus, Sfx.InterfaceBus };
    public const double VolumeStep = .05;
    private readonly float[] _volumes = { 1, 1, 1, 1 };
    public float Volume(string bus) => _volumes[Array.IndexOf(VolumeBuses, bus)];

    // The keys that open the commander's production pages, in CommandPanel.ProductionPage order
    // (units, buildings, upgrades, zones). F1-F4 also open them unless a page here uses the key.
    private readonly Shortcut[] _pageKeys = (Shortcut[])Shortcut.DefaultPages.Clone();
    // Read by the command panel and the first-match guide; the defaults when there is no autoload (checks, previews).
    public static Shortcut PageKey(int page) => (Instance?._pageKeys ?? Shortcut.DefaultPages)[page];

    private string _path = DefaultPath;
    // Roles whose first-match guide (FirstMatchGuide) was finished or closed: "commander", "pilot".
    private readonly System.Collections.Generic.HashSet<string> _guidesDone = new();

    public bool GuideDone(string role) => _guidesDone.Contains(role);

    public void MarkGuideDone(string role)
    {
        if (_guidesDone.Add(role)) Save();
    }

    public override void _EnterTree() => Instance = this;

    public override void _ExitTree() { if (Instance == this) Instance = null; }

    public override void _Ready()
    {
        GetTree().Root.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        Load(DefaultPath);
    }

    // Reads and applies a settings file; a missing or unreadable one gives the defaults.
    // Later saves go to the same file (checks use their own instead of the player's).
    public void Load(string path)
    {
        _path = path;
        var config = new ConfigFile();
        config.Load(path);
        ApplyLanguage(config.GetValue("interface", "language", Lang.Default).AsString());
        CameraShake = config.GetValue("display", "camera_shake", true).AsBool();
        BlockLook = config.GetValue("display", "block_graphics", false).AsBool();
        SharpRender = config.GetValue("display", "sharp_render", true).AsBool();
        ApplyRenderScale();
        Fullscreen = config.GetValue("display", "fullscreen", false).AsBool();
        EdgeScrollSpeed = ClampEdgeScroll((float)config.GetValue("camera", "edge_scroll_speed", 1f).AsDouble());
        ApplyWindowMode();
        foreach (string bus in VolumeBuses) ApplyVolume(bus, (float)config.GetValue("sound", bus.ToLowerInvariant(), 1f).AsDouble());
        LoadPageKeys(config);
        _guidesDone.Clear();
        if (config.HasSection("guide"))
            foreach (string role in config.GetSectionKeys("guide"))
                if (config.GetValue("guide", role, false).AsBool()) _guidesDone.Add(role);
    }

    public void Save()
    {
        var config = new ConfigFile();
        config.SetValue("interface", "language", Language);
        config.SetValue("display", "camera_shake", CameraShake);
        config.SetValue("display", "block_graphics", BlockLook);
        config.SetValue("display", "sharp_render", SharpRender);
        config.SetValue("display", "fullscreen", Fullscreen);
        config.SetValue("camera", "edge_scroll_speed", EdgeScrollSpeed);
        foreach (string bus in VolumeBuses) config.SetValue("sound", bus.ToLowerInvariant(), Volume(bus));
        for (int page = 0; page < _pageKeys.Length; page++) config.SetValue("keys", PageKeyNames[page], _pageKeys[page].ToString());
        foreach (string role in _guidesDone) config.SetValue("guide", role, true);
        if (config.Save(_path) != Error.Ok) GD.PushWarning($"Settings: could not save {_path}");
    }

    public void SetLanguage(string language)
    {
        string before = Language;
        ApplyLanguage(language);
        Save();
        if (Language != before) LanguageChanged?.Invoke();
    }

    public void SetCameraShake(bool enabled)
    {
        if (CameraShake == enabled) return;
        CameraShake = enabled;
        Save();
    }

    public void SetBlockLook(bool enabled)
    {
        if (BlockLook == enabled) return;
        BlockLook = enabled;
        Save();
    }

    public void SetSharpRender(bool enabled)
    {
        if (SharpRender == enabled) return;
        SharpRender = enabled;
        ApplyRenderScale();
        Save();
    }

    public void SetFullscreen(bool enabled)
    {
        if (Fullscreen == enabled) return;
        Fullscreen = enabled;
        ApplyWindowMode();
        Save();
        FullscreenChanged?.Invoke();
    }

    public void SetEdgeScrollSpeed(float speed)
    {
        speed = ClampEdgeScroll(speed);
        if (Mathf.IsEqualApprox(EdgeScrollSpeed, speed)) return;
        EdgeScrollSpeed = speed;
        Save();
    }

    public void SetVolume(string bus, float volume)
    {
        float before = Volume(bus);
        ApplyVolume(bus, volume);
        if (!Mathf.IsEqualApprox(Volume(bus), before)) Save();
    }

    // Unreadable or out-of-range values (a hand-edited file) fall back inside the slider's range. The
    // ear hears ratios, so the slider is squared: half way sounds about half as loud.
    private void ApplyVolume(string bus, float volume)
    {
        volume = float.IsFinite(volume) ? (float)Mathf.Clamp(Mathf.Snapped((double)volume, VolumeStep), 0, 1) : 1;
        _volumes[Array.IndexOf(VolumeBuses, bus)] = volume;
        int index = AudioServer.GetBusIndex(bus);
        if (index < 0) return;
        AudioServer.SetBusMute(index, volume == 0);
        AudioServer.SetBusVolumeDb(index, Mathf.LinearToDb(Mathf.Max(volume * volume, .0001f)));
    }

    private static readonly string[] PageKeyNames = { "page_units", "page_build", "page_upgrades", "page_zones" };

    // An unusable or repeated key (a hand-edited file) puts all four back, so no page is left without its own key.
    private void LoadPageKeys(ConfigFile config)
    {
        var keys = (Shortcut[])Shortcut.DefaultPages.Clone();
        bool valid = true;
        for (int page = 0; page < keys.Length; page++)
            if (config.HasSectionKey("keys", PageKeyNames[page]))
                valid &= Shortcut.TryParse(config.GetValue("keys", PageKeyNames[page]).AsString(), out keys[page]);
        valid &= keys.Distinct().Count() == keys.Length;
        (valid ? keys : Shortcut.DefaultPages).CopyTo(_pageKeys, 0);
    }

    // Gives the page this key. A key another page has is swapped with it. False when the match needs the key.
    public bool SetPageKey(int page, Shortcut shortcut)
    {
        if (!shortcut.Usable) return false;
        int other = Array.IndexOf(_pageKeys, shortcut);
        if (other == page) return true;
        if (other >= 0) _pageKeys[other] = _pageKeys[page];
        _pageKeys[page] = shortcut;
        Save();
        return true;
    }

    public void ResetPageKeys()
    {
        Shortcut.DefaultPages.CopyTo(_pageKeys, 0);
        Save();
    }

    // Out-of-range or unreadable values (a hand-edited file) fall back inside the slider's range.
    private static float ClampEdgeScroll(float speed) =>
        float.IsFinite(speed) ? Mathf.Clamp(Mathf.Snapped(speed, 0.1f), EdgeScrollMin, EdgeScrollMax) : 1f;

    public override void _UnhandledInput(InputEvent input)
    {
        if (input is not InputEventKey { Pressed: true, Echo: false, AltPressed: true } key) return;
        if (key.Keycode != Key.Enter && key.Keycode != Key.KpEnter) return;
        GetViewport().SetInputAsHandled();
        SetFullscreen(!Fullscreen);
    }

    // Applies at once. Only switches when the window is in the other state, so a maximized window
    // stays maximized when fullscreen is off. A game embedded in the editor stays windowed (Godot refuses).
    private void ApplyWindowMode()
    {
        if (!IsInsideTree() || DisplayServer.GetName() == "headless") return;
        var mode = DisplayServer.WindowGetMode();
        bool full = mode == DisplayServer.WindowMode.Fullscreen || mode == DisplayServer.WindowMode.ExclusiveFullscreen;
        if (Fullscreen && !full) DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
        else if (!Fullscreen && full) DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
    }

    // Applies at once, in the lobby and in a match alike: only the window's own viewport is scaled.
    private void ApplyRenderScale()
    {
        if (IsInsideTree()) GetTree().Root.Scaling3DScale = SharpRender ? SharpRenderScale : 1f;
    }

    private void ApplyLanguage(string language)
    {
        Language = Lang.IsSupported(language) ? language : Lang.Default;
        TranslationServer.SetLocale(Language);
    }
}
