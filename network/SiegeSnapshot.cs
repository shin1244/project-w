public enum SiegeMode { Mobile, Deploying, Deployed, Packing }

// SIEGE_STATE id mode startTick endTick. Stable modes have zero timing fields.
public readonly record struct SiegeSnapshot(uint UnitId, SiegeMode Mode, uint StartTick, uint EndTick)
{
    public bool Transitioning => Mode is SiegeMode.Deploying or SiegeMode.Packing;
    public float DeploymentAt(double tick)
    {
        if (!Transitioning) return Mode == SiegeMode.Deployed ? 1 : 0;
        float progress = tick <= StartTick ? 0 : tick >= EndTick ? 1 : (float)((tick - StartTick) / (EndTick - StartTick));
        return Mode == SiegeMode.Deploying ? progress : 1 - progress;
    }

    public static bool TryRead(MessageReader fields, out SiegeSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), (SiegeMode)fields.Word(4), fields.UInt(), fields.UInt());
        return fields.Done && snapshot.UnitId != 0 &&
            (snapshot.Transitioning ? snapshot.EndTick > snapshot.StartTick : snapshot.StartTick == 0 && snapshot.EndTick == 0);
    }
}
