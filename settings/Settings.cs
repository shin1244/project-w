using Godot;
using System;

// The player's own preferences, kept in user://settings.cfg across restarts: the interface
// language, camera shake, block graphics and sharp rendering the lobby's settings panel picks, and which first-match guides are done. A first run is in English, whatever the system
// language (docs/settings.md). Autoloaded first, so the other autoloads already see the chosen
// language.
public partial class Settings : Node
{
    public const string DefaultPath = "user://settings.cfg";

    public static Settings Instance { get; private set; }
    public event Action LanguageChanged;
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

    private string _path = DefaultPath;
    // Roles whose first-match guide (FirstMatchGuide) was finished or closed: "commander", "hero".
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
