using Godot;
using System.Collections.Generic;

// Turns the stream of hits on our own side into news worth a sound (docs/sound.md). Hits close to
// each other in place and time are one attack. An attack is told once when it starts out of sight,
// and again only if it is still going on much later. An attack the player is watching is not news.
public sealed class AttackNews
{
    public const float SamePlace = 30;
    public const ulong Over = 8000, Reminder = 30000;

    private sealed class Attack
    {
        public Vector3 Position;
        public ulong LastHit, LastKnown;
    }

    private readonly List<Attack> _attacks = new();

    public void Clear() => _attacks.Clear();

    // One hit at a time now (milliseconds). True when the player should be told.
    public bool Hit(Vector3 position, bool seen, ulong now)
    {
        _attacks.RemoveAll(attack => now - attack.LastHit > Over);
        Attack current = Nearest(position);
        bool started = current == null;
        if (started) _attacks.Add(current = new Attack { LastKnown = now });
        current.Position = position; // The attack moves with its last hit.
        current.LastHit = now;
        bool tell = !seen && (started || now - current.LastKnown >= Reminder);
        if (seen || tell) current.LastKnown = now;
        return tell;
    }

    // The nearest attack, not just any in range: a building between two attacks must not pull one onto
    // the other and leave the first place looking new.
    private Attack Nearest(Vector3 position)
    {
        Attack nearest = null;
        float best = SamePlace * SamePlace;
        foreach (Attack attack in _attacks)
        {
            float distance = attack.Position.DistanceSquaredTo(position);
            if (distance > best) continue;
            (nearest, best) = (attack, distance);
        }
        return nearest;
    }
}
