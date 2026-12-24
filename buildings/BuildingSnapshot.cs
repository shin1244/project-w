using Godot;

// BUILDING type id side x z yaw(radians)
public readonly record struct BuildingSnapshot(uint BuildingType, uint Id, uint SideId, Vector3 Position, float Yaw)
{
    public static bool TryRead(MessageReader fields, out BuildingSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.UInt(), fields.UInt(), fields.Point(), fields.Float());
        return fields.Done && snapshot.BuildingType <= BuildingCatalog.Last && snapshot.Id != 0 && snapshot.SideId != 0;
    }
}
