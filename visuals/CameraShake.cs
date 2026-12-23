using Godot;

// A short camera jolt for heavy blows near the view: pourCannon shells landing, siege ram impacts, units torn
// apart by a blast. It moves only the camera's lens offset (HOffset/VOffset), never its position, so camera
// controls, minimap framing and picking are unaffected. Presentation only; the lobby settings can turn it off.
public partial class CameraShake : Node
{
    private const float MaxOffset = .55f, Decay = 2.4f, Frequency = 31;
    // UnitWarmUp blows units up behind the loading screen.
    public static bool Muted { get; set; }
    private float _trauma, _time;
    private Camera3D _camera;

    // strength 0..1. Falls off with distance from the centre of the view and does nothing off screen.
    public static void Kick(Node from, Vector3 at, float strength)
    {
        Camera3D camera = from?.GetViewport()?.GetCamera3D();
        if (Muted || camera == null || !camera.IsInsideTree() || !Settings.CameraShakeEnabled) return;
        Vector2 screen = camera.UnprojectPosition(at);
        Vector2 size = camera.GetViewport().GetVisibleRect().Size;
        if (camera.IsPositionBehind(at) || screen.X < 0 || screen.Y < 0 || screen.X > size.X || screen.Y > size.Y) return;
        float fromCentre = (screen - size / 2).Length() / (size.Length() / 2);
        var shake = camera.GetNodeOrNull<CameraShake>(nameof(CameraShake));
        if (shake == null)
        {
            shake = new CameraShake { Name = nameof(CameraShake), _camera = camera };
            camera.AddChild(shake);
        }
        shake._trauma = Mathf.Min(1, shake._trauma + strength * Mathf.Lerp(1, .45f, fromCentre));
    }

    public override void _Process(double delta)
    {
        if (_camera == null) return;
        _time += (float)delta;
        _trauma = Mathf.Max(0, _trauma - Decay * (float)delta);
        float amount = _trauma * _trauma * MaxOffset * (_camera.Projection == Camera3D.ProjectionType.Orthogonal ? _camera.Size / 40 : 1);
        _camera.HOffset = amount * Mathf.Sin(_time * Frequency);
        _camera.VOffset = amount * Mathf.Sin(_time * Frequency * 1.37f + 1.1f);
    }
}
