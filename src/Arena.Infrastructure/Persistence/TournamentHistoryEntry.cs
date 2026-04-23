namespace Arena.Infrastructure.Persistence;

/// <summary>
/// Represents one persisted tournament history summary row.
/// </summary>
public sealed record TournamentHistoryEntry(
    Guid TournamentId,
    DateTimeOffset CompletedAt,
    string ChampionTeamName,
    string RunnerUpTeamName,
    string ThirdPlaceTeamName,
    string TopBettorName,
    int TopBettorBalance,
    string TournamentSummary,
    string SummaryJson);
