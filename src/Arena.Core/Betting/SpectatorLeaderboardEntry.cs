namespace Arena.Core.Betting;

/// <summary>
/// Represents one spectator's tournament balance for bettor podium ranking.
/// </summary>
public sealed record SpectatorLeaderboardEntry(Guid SpectatorId, int TournamentBalance);