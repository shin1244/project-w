using Godot;

// Rotate the two rigid links around their baked pivots. The bend direction
// comes from the original knee/elbow, and the sole stays level through stance.
internal sealed class WalkerLimb(Node3D root, string jointName, string tipName)
{
    private readonly Node3D _joint = root.GetNode<Node3D>(jointName);
    private readonly Node3D _tip = root.GetNode<Node3D>($"{jointName}/{tipName}");

    public void Place(Vector3 offset, Vector3 slide)
    {
        Vector3 upper = _joint.Position, lower = _tip.Position;
        if (offset.IsZeroApprox())
        {
            root.Rotation = slide;
            _joint.Basis = _tip.Basis = Basis.Identity;
            return;
        }
        Vector3 reach = upper + lower + offset;
        float a = upper.Length(), b = lower.Length();
        float distance = Mathf.Clamp(reach.Length(), Mathf.Abs(a - b) + .001f, a + b - .001f);
        Vector3 axis = reach.Normalized();
        float along = (a * a - b * b + distance * distance) / (2 * distance);
        Vector3 pole = upper.Slide((upper + lower).Normalized()).Slide(axis).Normalized();
        Vector3 bend = axis * along + pole * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
        Basis first = new(new Quaternion(upper.Normalized(), bend.Normalized()));
        Basis second = new(new Quaternion(lower.Normalized(), (axis * distance - bend).Normalized()));
        root.Basis = Basis.FromEuler(slide) * first;
        _joint.Basis = first.Transposed() * second;
        _tip.Basis = second.Transposed();
    }

    public Vector3 Contact(Node3D plane) =>
        plane.ToLocal(_tip.GlobalPosition) - Vector3.Up * (root.Position + _joint.Position + _tip.Position).Y;
}
