namespace Arena.Infrastructure.Multiplayer;

/// <summary>
/// Defines which permissions a participant has within a host-authoritative session.
/// </summary>
public enum SessionParticipantRole
{
    Host = 0,
    Player = 1,
    Spectator = 2
}