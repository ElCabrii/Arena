namespace Arena.Infrastructure.Persistence;

/// <summary>
/// Represents one persisted bettor standing for a completed tournament.
/// </summary>
public sealed record TournamentBettorStandingEntry(
    Guid TournamentId,
    Guid SpectatorId,
    string Username,
    int FinalBalance,
    int Rank);
