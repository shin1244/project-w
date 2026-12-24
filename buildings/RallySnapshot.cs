using Godot;

public readonly record struct RallySnapshot(uint BuildingId, bool Enabled, Vector3 Position, uint ResourceId)
{
    public static bool TryRead(MessageReader fields, out RallySnapshot snapshot)
    {
        uint building = fields.UInt();
        int target = fields.Word(3); // CLEAR, MOVE or GATHER.
        snapshot = new(building, target != 0, target == 0 ? Vector3.Zero : fields.Point(), target == 2 ? fields.UInt() : 0);
        return fields.Done && building != 0 && (target != 2 || snapshot.ResourceId != 0);
    }
}
