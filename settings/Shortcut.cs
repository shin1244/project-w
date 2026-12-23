using Godot;
using System.Linq;

// A key with its modifiers, for the shortcuts the player can choose (docs/settings.md). Keys are the
// physical US-layout ones, so they work the same while a Korean input method is on.
public readonly record struct Shortcut(Key Key, bool Ctrl = false, bool Shift = false, bool Alt = false)
{
    // The commander's production pages in CommandPanel.ProductionPage order: units, buildings, upgrades, zones.
    public static readonly Shortcut[] DefaultPages =
        { new(Key.Q, Ctrl: true), new(Key.W, Ctrl: true), new(Key.E, Ctrl: true), new(Key.R, Ctrl: true) };

    public static Shortcut From(InputEventKey input) => new(
        input.PhysicalKeycode != Key.None ? input.PhysicalKeycode : input.Keycode, input.CtrlPressed, input.ShiftPressed, input.AltPressed);

    public static bool IsModifier(Key key) => key is Key.Ctrl or Key.Shift or Key.Alt or Key.Meta or Key.Capslock or Key.None;

    private bool Plain => !Ctrl && !Shift && !Alt;

    // Whether a page can use it: not a key the match already needs. A page key is read before the
    // command cells and control groups, so taking one of theirs would silently switch it off.
    public bool Usable => !IsModifier(Key) && Key switch
    {
        // Read before the page keys, whatever the modifiers: cancel, minion lineup, camera home, fullscreen.
        Key.Escape or Key.Tab or Key.Space or Key.Enter or Key.KpEnter => false,
        // The command cells, the ping wheel and idle crews.
        Key.Q or Key.W or Key.E or Key.R or Key.A or Key.S or Key.D or Key.F or
            Key.Z or Key.X or Key.C or Key.V or Key.G or Key.Quoteleft or Key.Home => !Plain,
        // Control groups: recall is the plain number, save is Ctrl.
        >= Key.Key1 and <= Key.Key9 or >= Key.Kp1 and <= Key.Kp9 => Shift || Alt,
        // Closes the window.
        Key.F4 => !Alt,
        _ => true
    };

    // As shown on buttons and saved in settings.cfg, such as "Ctrl+Q".
    public override string ToString() =>
        (Ctrl ? "Ctrl+" : "") + (Shift ? "Shift+" : "") + (Alt ? "Alt+" : "") + OS.GetKeycodeString(Key);

    public static bool TryParse(string text, out Shortcut shortcut)
    {
        string[] parts = (text ?? "").Split('+');
        string[] modifiers = parts[..^1];
        shortcut = new(OS.FindKeycodeFromString(parts[^1]), modifiers.Contains("Ctrl"), modifiers.Contains("Shift"), modifiers.Contains("Alt"));
        return shortcut.Usable;
    }
}
