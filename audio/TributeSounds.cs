using System.Collections.Generic;

// Alerts for the centre stone, read from two TRIBUTE states in a row (docs/sound.md). The join
// snapshot has nothing before it, so it stays silent.
public static class TributeSounds
{
    public static IEnumerable<string> Between(TributeSnapshot previous, TributeSnapshot next)
    {
        if (previous == null || next == null) yield break;
        bool sameChannel = next.CapturerId == previous.CapturerId && next.ChannelStartTick == previous.ChannelStartTick;
        // Completion takes the stone away, so a channel that ends while it stays up was interrupted.
        if (previous.Channeling && next.Active && next.EventId == previous.EventId && !sameChannel) yield return "tribute-break";
        if (next.Channeling && (!previous.Channeling || !sameChannel)) yield return "tribute-channel";
        if (next.Team1Count + next.Team2Count > previous.Team1Count + previous.Team2Count) yield return "ram-depart";
    }
}
