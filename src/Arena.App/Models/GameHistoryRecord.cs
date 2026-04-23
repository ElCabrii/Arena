namespace Arena.App.Models;

public sealed record GameHistoryRecord(
    Guid TournamentId,
    DateTimeOffset CompletedAt,
    string ChampionTeamName,
    string RunnerUpTeamName,
    string ThirdPlaceTeamName,
    string TopBettorName,
    int TopBettorBalance,
    string TournamentSummary,
    IReadOnlyList<string> MatchSummaries,
    IReadOnlyList<string> BettorStandings,
    IReadOnlyList<string> ParticipantUsers);