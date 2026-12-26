using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

// The player's settings (settings/Settings.cs, lobby/SettingsPanel.cs): defaults, saving and
// loading again as a restart does, the language and its English text. Works on its
// own file so the player's user://settings.cfg is never written.
public partial class SettingsChecks : Node
{
    private const string Path = "user://settings-checks.cfg";
    // Korean reaching Lang.T other than as a literal at the call.
    private static readonly string[] Indirect =
    {
        "한국", "미국", "독일", "호주", "목재", "기름", "마석", "에테르",
        "연결 실패: {0}", "서버 연결이 종료되었습니다.", "서버 연결 종료: {0}", "전송 대기열이 가득 찼습니다. 서버 연결을 확인해 주세요.",
        "전송 시간이 초과되었습니다. 서버 연결을 확인해 주세요.", "전송 실패: {0}",
    };

    private Settings _settings;

    public override async void _Ready()
    {
        try
        {
            _settings = Settings.Instance;
            Check(_settings != null && GetTree().Root.AutoTranslateMode == AutoTranslateModeEnum.Disabled,
                "Settings autoload runs and turns label auto-translation off");
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(Path));
            CheckEnglishText();
            CheckDefaultsAndRestart();
            CheckShopItems();
            await CheckLobbyPanel();
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(Path));
            _settings.Load(Settings.DefaultPath);
            GD.Print("PASS: settings default to English at full volume, apply at once, save and load back; lobby text and shop items follow the language");
            // Let go of the screen's styles and textures before the engine checks for leaks.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GetTree().Quit();
        }
        catch (Exception error) { GD.PushError(error.ToString()); GetTree().Quit(1); }
    }

    // Every Korean string passed to Lang.T or Lang.F has English with the same placeholders.
    private static void CheckEnglishText()
    {
        var english = GD.Load<Translation>("res://locale/en.po");
        Check(english != null && english.Locale == Lang.English, "locale/en.po loads as the English translation");
        var literal = new Regex(@"Lang\.(T|F)\(\s*""((?:[^""\\]|\\.)*)""(?:\s*,\s*""(\w+)"")?");
        var used = new List<(string Text, string Context)>();
        foreach (string file in Sources("res://"))
            foreach (Match match in literal.Matches(FileAccess.GetFileAsString(file)))
                used.Add((Regex.Unescape(match.Groups[2].Value), match.Groups[1].Value == "T" && match.Groups[3].Success ? match.Groups[3].Value : ""));
        Check(used.Count > 100, $"Found the translated strings in the source ({used.Count})");
        used.AddRange(Indirect.Select(text => (text, "")));
        var placeholder = new Regex(@"\{\d+(:[^}]*)?\}");
        foreach (var (text, context) in used.Distinct())
        {
            string translated = english.GetMessage(text, context);
            Check(translated != "", $"English for \"{text}\"{(context != "" ? $" ({context})" : "")}");
            string Holes(string s) => string.Join(",", placeholder.Matches(s).Select(m => m.Value).OrderBy(v => v));
            Check(Holes(translated) == Holes(text), $"English for \"{text}\" keeps its placeholders");
        }
    }

    private static IEnumerable<string> Sources(string folder)
    {
        foreach (string directory in DirAccess.GetDirectoriesAt(folder))
            if (!directory.StartsWith('.') && directory is not ("tests" or "tools" or "previews" or "bin" or "obj"))
                foreach (string file in Sources(folder.PathJoin(directory))) yield return file;
        foreach (string file in DirAccess.GetFilesAt(folder))
            if (file.EndsWith(".cs")) yield return folder.PathJoin(file);
    }

    private void CheckDefaultsAndRestart()
    {
        _settings.Load(Path);
        Check(_settings.Language == Lang.English && TranslationServer.GetLocale() == Lang.English, "A first run is in English");
        Check(Lang.T("방 목록") == "Rooms" && Lang.T("입장", "lobby") == "Enter" && Lang.T("입장", "room") == "Join",
            "English text, told apart by context");
        Check(Lang.F("{0}초 후 시작", 5) == "Starting in 5s", "Formatted English");
        Check(Lang.T("아직 번역하지 않은 문장") == "아직 번역하지 않은 문장", "Untranslated text stays Korean");

        int changes = 0;
        void Count() => changes++;
        _settings.LanguageChanged += Count;
        _settings.SetLanguage(Lang.Korean);
        _settings.SetLanguage(Lang.Korean);
        _settings.LanguageChanged -= Count;
        Check(changes == 1 && TranslationServer.GetLocale() == Lang.Korean && Lang.T("방 목록") == "방 목록",
            "Korean applies at once and is announced once");

        var file = new ConfigFile();
        Check(file.Load(Path) == Error.Ok && file.GetValue("interface", "language").AsString() == Lang.Korean, "The choice is saved");
        // A restart reads the file again.
        _settings.Load(Path);
        Check(_settings.Language == Lang.Korean && TranslationServer.GetLocale() == Lang.Korean, "The saved choice comes back after a restart");

        // A finished or closed first-match guide stays off for that role only, across restarts.
        Check(!_settings.GuideDone("commander") && !_settings.GuideDone("hero"), "A first run shows both first-match guides");
        _settings.MarkGuideDone("commander");
        _settings.Load(Path);
        Check(_settings.GuideDone("commander") && !_settings.GuideDone("hero") && _settings.Language == Lang.Korean,
            "A finished guide is remembered with the language after a restart");

        file.SetValue("interface", "language", "xx");
        file.Save(Path);
        _settings.Load(Path);
        Check(_settings.Language == Lang.English, "A broken file falls back to valid settings");

        file.SetValue("display", "block_look", true);
        file.Save(Path);
        _settings.Load(Path);
        Check(!_settings.BlockLook, "Block graphics saved while they were the default do not turn them on");
    }

    // Shop items come from the server in Korean (ITEM_CATALOG): English names follow the item key
    // and effects are worded from the server's numbers. What this client does not know stays Korean.
    private void CheckShopItems()
    {
        const string line = "ITEM_CATALOG 3" +
            " 1 \"sword\" \"검\" \"공격력\\u0020+9\\u0020·\\u0020최대\\u0020체력\\u0020+20\" 1 0 0 2 attack 9 maxHp 20" +
            " 2 \"not_in_po\" \"새\\u0020장비\" \"새\\u0020효과\\u0020+1\" 1 0 0 0" +
            " 3 \"boots\" \"장화\" \"이동\\u0020속도\\u0020+0.5\" 1 0 0 0";
        Check(PilotItemDefinition.TryReadCatalog(ServerLines.Fields(line), out var items) &&
            !PilotItemDefinition.TryReadCatalog(ServerLines.Fields(line.Replace("attack 9", "attack NaN")), out _),
            "Item effects parse, and a broken one rejects the catalog");
        Check(_settings.Language == Lang.English && items[0].DisplayName == Lang.T("sword", "item") && items[0].DisplayName != "검" &&
            items[0].EffectText == "Attack +9 · Max HP +20", "An item shows English by its key, with its effects worded from the server's numbers");
        Check(items[1].DisplayName == "새 장비" && items[1].EffectText == "새 효과 +1" && items[2].EffectText == "이동 속도 +0.5",
            "An unknown key or an item without effects shows the server's Korean");
        _settings.SetLanguage(Lang.Korean);
        Check(items[0].DisplayName == "검" && items[0].EffectText == "공격력 +9 · 최대 체력 +20", "Korean shows the server's name");
        _settings.SetLanguage(Lang.English);
    }

    private async Task CheckLobbyPanel()
    {
        DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(Path));
        _settings.Load(Path);
        var lobby = GD.Load<PackedScene>("res://lobby/Lobby.tscn").Instantiate<Lobby>();
        AddChild(lobby);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var panel = lobby.GetNode<SettingsPanel>("SettingsPanel");
        var enter = lobby.GetNode<Button>("%PrimaryButton");
        Check(!panel.Visible && panel.OpenButton.Text == "Settings" && enter.Text == "Enter" &&
            lobby.GetNode<Label>("%Description").Text == "Enter as a guest", "The lobby opens in English with a settings button");

        panel.OpenButton.EmitSignal(BaseButton.SignalName.Pressed);
        Check(panel.Visible && panel.LanguagePicker.Selected == 0 && panel.CameraShakeToggle.ButtonPressed &&
            panel.CameraShakeToggle.Text == "Camera shake", "The panel opens on the current settings, camera shake on by default");
        Check(!panel.BlockLookToggle.ButtonPressed && panel.BlockLookToggle.Text == "Block graphics" && !_settings.BlockLook,
            "Block graphics are off by default");
        // Rendered runs only: Godot --path . --resolution 1600x900 res://tests/SettingsChecks.tscn -- --capture
        if (OS.GetCmdlineUserArgs().Contains("--capture"))
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using ViewportTexture texture = GetViewport().GetTexture();
            using Image image = texture.GetImage();
            image.SavePng("res://docs/images/lobby-settings.png");
        }
        panel.LanguagePicker.Select(1);
        panel.LanguagePicker.EmitSignal(OptionButton.SignalName.ItemSelected, 1);
        Check(_settings.Language == Lang.Korean && enter.Text == "입장" && panel.OpenButton.Text == "설정" &&
            lobby.GetNode<Label>("%Description").Text == "게스트 입장", "Choosing Korean changes the open screen at once");

        panel.Close();
        Check(!panel.Visible, "The panel closes");
        panel.OpenButton.EmitSignal(BaseButton.SignalName.Pressed);
        Check(panel.LanguagePicker.Selected == 1, "Reopening shows the saved choice");
        panel.LanguagePicker.EmitSignal(OptionButton.SignalName.ItemSelected, 0);
        Check(enter.Text == "Enter", "Choosing English changes it back");
        panel.CameraShakeToggle.ButtonPressed = false;
        _settings.Load(Path);
        Check(!_settings.CameraShake && !Settings.CameraShakeEnabled && _settings.Language == Lang.English,
            "Turning camera shake off is saved and read back");
        panel.Close();
        panel.OpenButton.EmitSignal(BaseButton.SignalName.Pressed);
        Check(!panel.CameraShakeToggle.ButtonPressed, "Reopening shows camera shake off");
        panel.CameraShakeToggle.ButtonPressed = true;
        Check(_settings.CameraShake, "Turning it back on applies at once");
        panel.BlockLookToggle.ButtonPressed = true;
        _settings.Load(Path);
        Check(_settings.BlockLook && _settings.CameraShake, "Turning block graphics on is saved and read back");
        panel.Close();
        panel.OpenButton.EmitSignal(BaseButton.SignalName.Pressed);
        Check(panel.BlockLookToggle.ButtonPressed, "Reopening shows block graphics on");
        panel.BlockLookToggle.ButtonPressed = false;
        _settings.Load(Path);
        Check(!_settings.BlockLook, "Turning block graphics back off is saved");
        Check(_settings.SharpRender && GetTree().Root.Scaling3DScale == Settings.SharpRenderScale,
            "Sharp rendering starts on and scales the window's 3D drawing");
        panel.SharpRenderToggle.ButtonPressed = false;
        Check(GetTree().Root.Scaling3DScale == 1f, "Turning sharp rendering off applies at once");
        _settings.Load(Path);
        Check(!_settings.SharpRender && GetTree().Root.Scaling3DScale == 1f, "Sharp rendering off is saved and read back");
        panel.SharpRenderToggle.ButtonPressed = true;
        Check(!_settings.Fullscreen && !panel.FullscreenToggle.ButtonPressed, "Fullscreen starts off");
        panel.FullscreenToggle.ButtonPressed = true;
        _settings.Load(Path);
        Check(_settings.Fullscreen, "Turning fullscreen on is saved and read back");
        _settings.SetFullscreen(false);
        Check(!panel.FullscreenToggle.ButtonPressed, "An open panel follows a fullscreen change made elsewhere (Alt+Enter)");
        _settings.Load(Path);
        Check(!_settings.Fullscreen, "Turning fullscreen back off is saved");
        Check(_settings.EdgeScrollSpeed == 1f && panel.EdgeScrollSlider.Value == 1, "Edge scrolling starts at 1x");
        panel.EdgeScrollSlider.Value = 1.7;
        _settings.Load(Path);
        Check(Mathf.IsEqualApprox(_settings.EdgeScrollSpeed, 1.7f), "A new edge scrolling speed is saved and read back");
        _settings.SetEdgeScrollSpeed(99);
        Check(_settings.EdgeScrollSpeed == Settings.EdgeScrollMax, "Edge scrolling speed stays inside the slider's range");
        _settings.SetEdgeScrollSpeed(1);
        CheckVolumes(panel);
        CheckPageKeys(panel);
        lobby.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    // Each sound bus has its own slider. A change is heard at once and comes back after a restart.
    private void CheckVolumes(SettingsPanel panel)
    {
        static int Bus(string name) => AudioServer.GetBusIndex(name);
        Check(Settings.VolumeBuses.All(bus => Bus(bus) >= 0 && _settings.Volume(bus) == 1 && AudioServer.GetBusVolumeDb(Bus(bus)) == 0),
            "Every sound bus exists and starts at the mixed level");
        panel.Volumes.Slider(Sfx.WorldBus).Value = .5;
        Check(AudioServer.GetBusVolumeDb(Bus(Sfx.WorldBus)) < 0 && AudioServer.GetBusVolumeDb(Bus(Sfx.AlertBus)) == 0,
            "Turning the fight down applies at once and leaves the alerts alone");
        panel.Volumes.Slider(Sfx.InterfaceBus).Value = 0;
        Check(AudioServer.IsBusMute(Bus(Sfx.InterfaceBus)), "Zero is silent");
        float half = AudioServer.GetBusVolumeDb(Bus(Sfx.WorldBus));
        AudioServer.SetBusVolumeDb(Bus(Sfx.WorldBus), 0);
        _settings.Load(Path);
        Check(_settings.Volume(Sfx.WorldBus) == .5f && AudioServer.GetBusVolumeDb(Bus(Sfx.WorldBus)) == half && AudioServer.IsBusMute(Bus(Sfx.InterfaceBus)),
            "Volumes are saved and read back");
        panel.Close();
        panel.OpenButton.EmitSignal(BaseButton.SignalName.Pressed);
        Check(panel.Volumes.Slider(Sfx.WorldBus).Value == .5, "Reopening shows the saved volumes");
        var file = new ConfigFile();
        file.Load(Path);
        file.SetValue("sound", "world", float.NaN);
        file.SetValue("sound", "alerts", 40);
        file.Save(Path);
        _settings.Load(Path);
        Check(_settings.Volume(Sfx.WorldBus) == 1 && _settings.Volume(Sfx.AlertBus) == 1, "A broken volume falls back inside the slider's range");
        _settings.SetVolume(Sfx.InterfaceBus, 1);
        Check(!AudioServer.IsBusMute(Bus(Sfx.InterfaceBus)), "Turning a silent bus up brings it back");
    }

    // The commander's page keys: pick a page, press a key. Keys the match needs are refused and a taken one is swapped.
    private void CheckPageKeys(SettingsPanel panel)
    {
        void Type(Key key, bool ctrl = false, bool shift = false)
        {
            using var input = new InputEventKey { Pressed = true, Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl, ShiftPressed = shift };
            panel._Input(input);
        }
        void Pick(int page) => panel.PageKeyButton(page).EmitSignal(BaseButton.SignalName.Pressed);
        Shortcut Default(int page) => Shortcut.DefaultPages[page];
        Check(Enumerable.Range(0, 4).All(page => Settings.PageKey(page) == Default(page)), "Page keys start on the defaults");
        Type(Key.T);
        Check(Settings.PageKey(0) == Default(0), "A key without a picked page changes nothing");
        Pick(1);
        Type(Key.Ctrl, ctrl: true);
        foreach (Key key in new[] { Key.A, Key.Key1, Key.Space, Key.Tab, Key.Quoteleft }) Type(key);
        Type(Key.Key1, ctrl: true);
        Check(Settings.PageKey(1) == Default(1), "Keys the match already uses are refused");
        Type(Key.B, shift: true);
        _settings.Load(Path);
        Check(Settings.PageKey(1) == new Shortcut(Key.B, Shift: true) && panel.PageKeyButton(1).Text.EndsWith("Shift+B"),
            "A free key is taken after a refusal, saved and read back");
        Type(Key.T);
        Check(Settings.PageKey(1) == new Shortcut(Key.B, Shift: true), "Picking ends with the key");
        Pick(0);
        Type(Key.B, shift: true);
        Check(Settings.PageKey(0) == new Shortcut(Key.B, Shift: true) && Settings.PageKey(1) == Default(0), "Another page's key is swapped");
        Pick(2);
        Type(Key.Escape);
        Check(panel.Visible && Settings.PageKey(2) == Default(2), "Esc only cancels picking");

        var file = new ConfigFile();
        file.Load(Path);
        file.SetValue("keys", "page_zones", "Shift+B");
        file.Save(Path);
        _settings.Load(Path);
        Check(Enumerable.Range(0, 4).All(page => Settings.PageKey(page) == Default(page)), "A file with a repeated key falls back to the defaults");
        foreach (Key key in new[] { Key.F6, Key.Kp5, Key.Bracketleft })
            Check(Shortcut.TryParse(new Shortcut(key, Alt: true).ToString(), out var read) && read == new Shortcut(key, Alt: true), $"{key} reads back from its text");
        _settings.SetPageKey(3, new Shortcut(Key.T));
        panel.PageKeyReset.EmitSignal(BaseButton.SignalName.Pressed);
        _settings.Load(Path);
        Check(Settings.PageKey(3) == Default(3), "Reset puts the defaults back and saves them");
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
