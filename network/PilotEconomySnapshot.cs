using Godot;
using System;
using System.Linq;

public sealed record PilotItemDefinition(uint Id, string Key, string Name, string Description, int Cost, uint From, int Tier = 0,
    PilotItemEffect[] Effects = null)
{
    // The server names items in Korean. locale/en.po holds English by the item's key (context
    // "item"); a key it does not know, or Korean, shows the server's name.
    public string DisplayName
    {
        get
        {
            string text = Lang.T(Key, "item");
            return text != Key ? text : Name;
        }
    }

    // Worded here from the server's numbers. An item without effects shows the server's Korean description.
    public string EffectText => Effects is { Length: > 0 } ? string.Join(" · ", Effects.Select(effect => effect.Text)) : Description;

    public static bool TryReadCatalog(MessageReader fields, out PilotItemDefinition[] items)
    {
        items = new PilotItemDefinition[fields.Entries()];
        for (int i = 0; i < items.Length; i++)
        {
            uint id = fields.UInt();
            string key = fields.Text(), name = fields.Text(), description = fields.Text();
            int cost = fields.Count(), tier = fields.Count();
            uint from = fields.UInt();
            var effects = new PilotItemEffect[fields.Entries()];
            for (int e = 0; e < effects.Length; e++) effects[e] = new((PilotItemStat)fields.Word(5), fields.Float());
            items[i] = new(id, key, name, description, cost, from, tier, effects);
        }
        return fields.Done && items.Length is > 0 and <= 128 &&
            items.All(i => i.Id != 0 && !string.IsNullOrWhiteSpace(i.Name) && !string.IsNullOrWhiteSpace(i.Key)) &&
            items.Select(i => i.Id).Distinct().Count() == items.Length && FillTiers(items);
    }

    // An item's tier is how many upgrades it took. False when an upgrade starts from an unknown item.
    private static bool FillTiers(PilotItemDefinition[] items)
    {
        var byId = items.ToDictionary(i => i.Id);
        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            int depth = 1;
            var ancestor = item;
            long value = item.Cost;
            while (ancestor.From != 0)
            {
                if (++depth > 3 || !byId.TryGetValue(ancestor.From, out ancestor)) return false;
                value += ancestor.Cost;
            }
            if (value > int.MaxValue || item.Tier != 0 && item.Tier != depth) return false;
            items[i] = item with { Tier = depth };
        }
        return true;
    }
}

// In the order of the server's ITEM_CATALOG message.
public enum PilotItemStat { Attack, MaxHp, MoveSpeed, AttackSpeed, DamageReduction }

// One effect of an item as ITEM_CATALOG sends it (project-w-server hero_items.go, ItemEffect).
public sealed record PilotItemEffect(PilotItemStat Stat, float Value)
{
    public string Text => Stat switch
    {
        PilotItemStat.Attack => Lang.F("공격력 +{0:0.##}", Value),
        PilotItemStat.MaxHp => Lang.F("최대 체력 +{0:0.##}", Value),
        PilotItemStat.MoveSpeed => Lang.F("이동 속도 +{0:0.##}", Value),
        PilotItemStat.AttackSpeed => Lang.F("공격 속도 +{0:0.##}%", Value),
        _ => Lang.F("받는 피해 {0:0.##}% 감소 (고정 피해 제외)", Value)
    };
}

public sealed record PilotInventorySnapshot(int Gold, bool CanShop, bool HasForge, uint[] Items, bool[] Pending, int TeamTier = 1)
{
    public static bool TryRead(MessageReader fields, out PilotInventorySnapshot snapshot)
    {
        int gold = fields.Count();
        bool shop = fields.Bool(), forge = fields.Bool();
        var items = new uint[4];
        var pending = new bool[4];
        for (int i = 0; i < items.Length; i++) (items[i], pending[i]) = (fields.UInt(), fields.Bool());
        snapshot = new(gold, shop, forge, items, pending, fields.Count());
        return fields.Done && snapshot.TeamTier is >= 1 and <= 3 && !items.Zip(pending).Any(slot => slot.First == 0 && slot.Second);
    }
}

public readonly record struct ItemCrateSnapshot(uint Id, uint PlayerId, uint ItemId, uint CarrierId, Vector3 Position)
{
    public static bool TryRead(MessageReader fields, out ItemCrateSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.UInt(), fields.UInt(), fields.UInt(), fields.Point());
        return fields.Done && snapshot.Id != 0 && snapshot.PlayerId != 0 && snapshot.ItemId != 0;
    }
}

public readonly record struct RecallSnapshot(uint PilotId, uint Start, uint End)
{
    public bool Active => End != 0;
    public double Remaining(uint tick) => Math.Max(0, unchecked((int)(End-tick))) / 30.0;
    public static bool TryRead(MessageReader fields, out RecallSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.UInt(), fields.UInt());
        return fields.Done && snapshot.PilotId != 0 &&
            (snapshot.End == 0 ? snapshot.Start == 0 : unchecked((int)(snapshot.End - snapshot.Start)) > 0);
    }
}

public readonly record struct MarshalEffectSnapshot(uint UnitId, uint MarchUntil, uint RallyUntil)
{
    public static bool TryRead(MessageReader fields, out MarshalEffectSnapshot snapshot)
    {
        snapshot = new(fields.UInt(), fields.UInt(), fields.UInt());
        return fields.Done && snapshot.UnitId != 0;
    }
    public bool Marching(uint tick) => MarchUntil != 0 && unchecked((int)(MarchUntil-tick)) > 0;
    public bool Rallying(uint tick) => RallyUntil != 0 && unchecked((int)(RallyUntil-tick)) > 0;
}
