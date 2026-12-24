public readonly record struct PilotSkillProgressSnapshot(uint PilotType, int Level, int Points,
    bool UltimateLearned, int Q, int W, int E, int R, int Passive)
{
    public int Rank(int slot) => slot switch { 0 => Q, 1 => W, 2 => E, 3 => R, 4 => Passive, _ => 0 };
    public const int MaxPilotLevel = 14; // Server maxPilotLevel.

    public static bool TryRead(MessageReader fields, out PilotSkillProgressSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.Count(), fields.Count(), fields.Bool(), fields.Count(), fields.Count(), fields.Count(), fields.Count(),
            fields.Count());
        var (type, level, points, learned, q, w, e, r, passive) = snapshot;
        return fields.Done && UnitCatalog.IsPilot(type) && level is >= 1 and <= MaxPilotLevel && q <= 4 && w <= 4 && e <= 4 && r <= 1 && passive <= 4 &&
            (learned ? level >= 5 : r == 0) && (r == 0 || level >= 10) &&
            points + (learned ? 1 : 0) + q + w + e + r + passive == level - 1;
    }
}
