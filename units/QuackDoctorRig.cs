using Godot;

// Presentation only. The standard unit never enables the optional preview pack on its own.
public partial class QuackDoctorRig : Node3D
{
    [Export] public bool Overtime
    {
        get => GetNodeOrNull<Node3D>("Body/Overtime")?.Visible ?? false;
        set { if (GetNodeOrNull<Node3D>("Body/Overtime") is { } pack) pack.Visible = value; }
    }
}
