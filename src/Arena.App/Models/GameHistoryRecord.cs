namespace Arena.App.Models;

public sealed record GameHistoryRecord(
    DateTimeOffset CompletedAt,
    string ChampionTeamName,
    string RunnerUpTeamName,
    string ThirdPlaceTeamName,
    string TopBettorName,
    int TopBettorBalance,
    string TournamentSummary);