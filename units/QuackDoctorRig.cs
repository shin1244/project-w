using Godot;

public partial class QuackDoctorRig : Node3D
{
    // Preview pose only. The GLB's gas tank is permanent equipment.
    [Export] public bool Overtime { get; set; }
}
