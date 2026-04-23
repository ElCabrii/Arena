using Arena.App.Models;

namespace Arena.App.ViewModels;

public sealed class GameHistoryRecordViewModel : ViewModelBase
{
    public GameHistoryRecordViewModel(GameHistoryRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        CompletedAt = record.CompletedAt.ToString("yyyy-MM-dd HH:mm");
        ChampionTeamName = record.ChampionTeamName;
        ChampionSummary = $"{record.ChampionTeamName} won";
        RunnerUpTeamName = record.RunnerUpTeamName;
        RunnerUpSummary = $"Runner-up: {record.RunnerUpTeamName}";
        ThirdPlaceTeamName = record.ThirdPlaceTeamName;
        ThirdPlaceSummary = $"Third place: {record.ThirdPlaceTeamName}";
        TopBettorSummary = $"{record.TopBettorName} · {record.TopBettorBalance}";
        TopBettorLabel = $"Top bettor: {TopBettorSummary}";
        TournamentSummary = record.TournamentSummary;
        MatchSummaries = record.MatchSummaries;
        BettorStandings = record.BettorStandings;
        ParticipantUsers = record.ParticipantUsers;
        ParticipantsLabel = record.ParticipantUsers.Count > 0
            ? $"Participants: {string.Join(", ", record.ParticipantUsers)}"
            : "Participants: not captured";
    }

    public string ChampionTeamName { get; }

    public string ChampionSummary { get; }

    public string CompletedAt { get; }

    public string RunnerUpTeamName { get; }

    public string RunnerUpSummary { get; }

    public string ThirdPlaceTeamName { get; }

    public string ThirdPlaceSummary { get; }

    public string TopBettorLabel { get; }

    public string TopBettorSummary { get; }

    public string TournamentSummary { get; }

    public IReadOnlyList<string> MatchSummaries { get; }

    public IReadOnlyList<string> BettorStandings { get; }

    public IReadOnlyList<string> ParticipantUsers { get; }

    public string ParticipantsLabel { get; }
}