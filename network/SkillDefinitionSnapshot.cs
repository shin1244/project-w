using System;
using System.Linq;

// In the order of the server's ABILITY message.
public enum SkillTargetMode { Point, Self, Enemy, Ally }

public readonly record struct SkillDefinitionSnapshot(uint UnitType, int Slot, string Id,
    SkillTargetMode Target, float Range, float Cooldown, bool MovesCaster)
{
    public static bool TryRead(MessageReader fields, out SkillDefinitionSnapshot snapshot)
    {
        bool building = fields.Word(2) == 1;
        snapshot = new(fields.UInt(), (int)fields.UInt(), fields.Text(), (SkillTargetMode)fields.Word(4), fields.Float(), fields.Float(), fields.Bool());
        return fields.Done && !building && snapshot.Slot is >= 0 and <= 4 && snapshot.Range >= 0 && snapshot.Cooldown >= 0 &&
            snapshot.Id.Length is >= 1 and <= 64 && snapshot.Id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
    }
}

[Flags]
public enum ControlRestrictions : uint { None = 0, Stun = 1, Root = 2, Silence = 4, Disarm = 8 }

public readonly record struct ControlSnapshot(uint Id, ControlRestrictions Flags);
