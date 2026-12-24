public enum PlayerRole { None, Commander, Pilot, Spectator }

public readonly record struct WelcomeSnapshot(uint PlayerId, uint Team, PlayerRole Role, uint? PilotType)
{
    public static bool TryRead(MessageReader fields, out WelcomeSnapshot snapshot)
    {
        uint player = fields.UInt(), team = fields.UInt();
        PlayerRole role = fields.Word(3) switch { 1 => PlayerRole.Commander, 2 => PlayerRole.Pilot, _ => PlayerRole.Spectator };
        snapshot = new(player, team, role, role == PlayerRole.Pilot ? fields.UInt() : null);
        return fields.Done && player != 0 && team == 0 == (role == PlayerRole.Spectator);
    }
}
