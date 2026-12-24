// Visible pilot mana is authoritative; never regenerate or spend it locally.
public readonly record struct ManaSnapshot(uint Id, int Current, int Maximum);

public readonly record struct ManaCostSnapshot(uint PilotType, int Slot, float Cost)
{
    public static bool TryRead(MessageReader fields, out ManaCostSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), (int)fields.UInt(), fields.Float());
        return fields.Done && UnitCatalog.IsPilot(snapshot.PilotType) && snapshot.Slot is >= 0 and <= 3 && snapshot.Cost >= 0;
    }
}
