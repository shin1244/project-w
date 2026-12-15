using Godot;

// A small line drawing for what a unit is doing, so the selection panel shows a picture, not a label.
public partial class ActivityGlyph : Control
{
    private UnitActivity? _activity;
    public UnitActivity? Activity { get => _activity; set { if (_activity != value) { _activity = value; QueueRedraw(); } } }

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(20, 20);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        if (Activity is not UnitActivity activity) return;
        Color ink = Hud.AccentBrass;
        const float width = 1.6f;
        void Line(float x1, float y1, float x2, float y2) => DrawLine(new(x1, y1), new(x2, y2), ink, width, true);
        void Shape(params Vector2[] points) => DrawPolyline(points, ink, width, true);
        switch (activity)
        {
            case UnitActivity.Gather: // Pick
                Shape(new(3, 8), new(9, 3), new(16, 3), new(19, 7));
                Line(11, 4, 5, 18);
                break;
            case UnitActivity.Attack:
            case UnitActivity.Dash:
                Shape(new(5, 14), new(14, 4), new(18, 3), new(17, 7), new(7, 16));
                Line(3, 12, 9, 18); Line(5, 16, 2, 19);
                if (activity == UnitActivity.Dash) { Line(1, 6, 6, 6); Line(1, 9, 4, 9); }
                break;
            case UnitActivity.Guard:
                Shape(new(10, 2), new(17, 4), new(17, 10), new(14, 15), new(10, 18), new(6, 15), new(3, 10), new(3, 4), new(10, 2));
                break;
            case UnitActivity.Hold: // Planted flag
                Line(5, 2, 5, 18); Shape(new(5, 3), new(16, 6), new(5, 10)); Line(2, 18, 9, 18);
                break;
            case UnitActivity.Build: // Hammer
                Shape(new(4, 4), new(13, 4), new(15, 7), new(4, 7), new(4, 4));
                Line(9, 7, 9, 18);
                break;
            case UnitActivity.Stun:
                foreach (Vector2 c in new Vector2[] { new(5, 8), new(15, 6), new(10, 15) })
                { Line(c.X - 3, c.Y, c.X + 3, c.Y); Line(c.X, c.Y - 3, c.X, c.Y + 3); }
                break;
            case UnitActivity.Channel: // Crystal
                Shape(new(10, 2), new(16, 8), new(10, 18), new(4, 8), new(10, 2));
                Line(4, 8, 16, 8);
                break;
            case UnitActivity.Inside: // Doorway
                Shape(new(4, 18), new(4, 6), new(10, 2), new(16, 6), new(16, 18));
                Line(8, 18, 8, 11); Line(8, 11, 12, 11); Line(12, 11, 12, 18);
                break;
            default: // Standing by or walking: footsteps
                DrawCircle(new(7, 13), 2.6f, ink, false, width, true);
                DrawCircle(new(13, 7), 2.6f, ink, false, width, true);
                break;
        }
    }
}
