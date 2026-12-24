// SKILL 시전자 슬롯 [대상ID | x z] [EMPOWERED]. 강화 여부는 상태 갱신 순서와 독립적이다.
public readonly record struct SkillActivationSnapshot(uint CasterId, int Slot, bool Empowered = false, uint? TargetId = null)
{
    public static bool TryRead(MessageReader fields, out SkillActivationSnapshot snapshot)
    {
        uint caster = fields.UInt(), slot = fields.UInt();
        uint? target = null;
        switch (fields.Word(3))
        {
            case 1: target = fields.UInt(); break;
            case 2: fields.Point(); break;
        }
        bool empowered = fields.Bool();
        snapshot = new(caster, (int)slot, empowered, target);
        return fields.Done && caster != 0 && target != 0 && slot <= (empowered ? 2 : 4);
    }
}

public readonly record struct SkillCooldownSnapshot(uint CasterId, int Slot, uint ReadyTick)
{
    public static bool TryRead(MessageReader fields, out SkillCooldownSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), (int)fields.UInt(), fields.UInt());
        return fields.Done && snapshot.CasterId != 0 && snapshot.Slot is >= 0 and <= 4;
    }
}

// SKILL_ACTIVE 시전자 슬롯 실행중(0|1). 쿨다운이 시작되기 전의 실행 상태를 별도로 동기화한다.
public readonly record struct SkillActiveSnapshot(uint CasterId, int Slot, bool Active)
{
    public static bool TryRead(MessageReader fields, out SkillActiveSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), (int)fields.UInt(), fields.Bool());
        return fields.Done && snapshot.CasterId != 0 && snapshot.Slot is >= 0 and <= 4;
    }
}
