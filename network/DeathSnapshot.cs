public enum DeathCause { None, Blade, Shot, Fire, Blast }

// DEATH id BLADE|SHOT|FIRE|BLAST: the weapon of the killing hit, sent once before the same tick's REMOVE.
// It only picks the death presentation; removal still follows REMOVE.
public readonly record struct DeathSnapshot(uint UnitId, DeathCause Cause)
{
    public static bool TryRead(MessageReader fields, out DeathSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), (DeathCause)fields.Word(5));
        return fields.Done && snapshot.UnitId != 0 && snapshot.Cause != DeathCause.None;
    }
}
