// BUILD_DEF: the server's terms for one building a crew can build.
public readonly record struct BuildingDefinition(uint BuildingType, long Wood, long Oil, double Seconds)
{
    public static bool TryRead(MessageReader fields, out BuildingDefinition snapshot)
    {
        snapshot = new(fields.UInt(), fields.Amount(), fields.Amount(), fields.Float());
        return fields.Done && BuildingCatalog.IsPlayerBuildable(snapshot.BuildingType) && snapshot.Seconds > 0;
    }
}
