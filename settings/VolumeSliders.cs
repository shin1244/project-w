using Godot;
using System;

// One slider per sound bus (Settings.Volume, docs/settings.md): the lobby's settings panel and the
// match's sound button both show this. Letting go of a slider plays a sound of that bus.
public partial class VolumeSliders : GridContainer
{
    private readonly Label[] _names = new Label[Settings.VolumeBuses.Length], _values = new Label[Settings.VolumeBuses.Length];
    private readonly HSlider[] _sliders = new HSlider[Settings.VolumeBuses.Length];

    public HSlider Slider(string bus) => _sliders[Array.IndexOf(Settings.VolumeBuses, bus)];

    // keepFocus: whether a slider may take the keyboard. A match keeps its keys for the game.
    public VolumeSliders(bool keepFocus = true)
    {
        Name = "Volumes";
        Columns = 3;
        AddThemeConstantOverride("h_separation", 12);
        AddThemeConstantOverride("v_separation", 6);
        for (int i = 0; i < _sliders.Length; i++)
        {
            int index = i;
            string bus = Settings.VolumeBuses[i];
            AddChild(_names[i] = Text(HorizontalAlignment.Left, 76));
            var slider = _sliders[i] = new HSlider
            {
                Name = bus, MaxValue = 1, Step = Settings.VolumeStep, FocusMode = keepFocus ? FocusModeEnum.All : FocusModeEnum.None,
                SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(150, 24)
            };
            slider.ValueChanged += value => { Settings.Instance?.SetVolume(bus, (float)value); ShowValue(index); };
            slider.DragEnded += changed => { if (changed) Sfx.Sample(bus); };
            AddChild(slider);
            AddChild(_values[i] = Text(HorizontalAlignment.Right, 52));
        }
        ApplyText();
        ShowSaved();
    }

    public VolumeSliders() : this(true) { }

    private static Label Text(HorizontalAlignment alignment, float width)
    {
        var label = new Label { HorizontalAlignment = alignment, CustomMinimumSize = new Vector2(width, 0) };
        label.AddThemeFontSizeOverride("font_size", 15);
        return label;
    }

    public void ApplyText()
    {
        string[] names = { Lang.T("전체", "volume"), Lang.T("전투", "volume"), Lang.T("알림", "volume"), Lang.T("조작음", "volume") };
        for (int i = 0; i < names.Length; i++) _names[i].Text = names[i];
    }

    public void ShowSaved()
    {
        for (int i = 0; i < _sliders.Length; i++)
        {
            _sliders[i].SetValueNoSignal(Settings.Instance?.Volume(Settings.VolumeBuses[i]) ?? 1);
            ShowValue(i);
        }
    }

    private void ShowValue(int index) => _values[index].Text = $"{Mathf.RoundToInt(_sliders[index].Value * 100)}%";
}
