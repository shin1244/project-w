using Godot;

// Keeps the mouse inside the game window during a match (Main adds it), so edge scrolling works in
// windowed mode and on several monitors (docs/controls.md). Godot's Confined mode clips the cursor
// once; Windows can drop that clip without telling Godot (a window activated over it, the game
// embedded in the editor, another program calling ClipCursor), and setting the same mode again does
// nothing. So this re-applies it when the window gets focus back and whenever the cursor is found
// outside the focused window. Leaving the match (lobby, room) frees the mouse.
public partial class MouseConfine : Node
{
    public override void _EnterTree() => Apply(force: false);

    public override void _ExitTree()
    {
        if (Input.MouseMode == Input.MouseModeEnum.Confined) Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusIn || what == NotificationWMWindowFocusIn) Apply(force: true);
    }

    public override void _Process(double delta)
    {
        // A button held down may be a drag (box select, camera pan); re-clipping releases mouse capture.
        if (Input.GetMouseButtonMask() != 0 || !Escaped()) return;
        Apply(force: true);
    }

    // True when the focused window's cursor is outside its client area: the clip was lost.
    private bool Escaped()
    {
        Window window = GetWindow();
        if (window == null || !window.HasFocus() || DisplayServer.GetName() == "headless") return false;
        var area = new Rect2I(DisplayServer.WindowGetPosition(), DisplayServer.WindowGetSize());
        return area.Size.X > 0 && !area.HasPoint(DisplayServer.MouseGetPosition());
    }

    private static void Apply(bool force)
    {
        // Godot skips a mode that is already set, so a lost clip is restored by leaving and re-entering it.
        if (force && Input.MouseMode == Input.MouseModeEnum.Confined) Input.MouseMode = Input.MouseModeEnum.Visible;
        Input.MouseMode = Input.MouseModeEnum.Confined;
    }
}
