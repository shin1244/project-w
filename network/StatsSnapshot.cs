// STATS id damage range interval speed sight armor. Unknown values remain absent until the server sends them.
// Armor is what each attack hit loses on this unit (server armor.go); buildings send 0.
public readonly record struct StatsSnapshot(uint Id, float Damage, float Range, float Interval, float Speed, float Sight, float Armor = 0);
