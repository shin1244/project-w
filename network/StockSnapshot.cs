// STOCK resource amount
public readonly record struct StockSnapshot(uint Resource, long Amount)
{
    public static bool TryRead(MessageReader fields, out StockSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.Amount());
        return fields.Done;
    }
}
