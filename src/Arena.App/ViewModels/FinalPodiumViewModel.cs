using CommunityToolkit.Mvvm.Input;
using Arena.App.Services;

namespace Arena.App.ViewModels;

public sealed class FinalPodiumViewModel : ViewModelBase
{
    public FinalPodiumViewModel(
        TournamentFlowService tournamentFlowService,
        BettingSessionService bettingSessionService,
        Action goHome,
        Action showHistory)
    {
        ArgumentNullException.ThrowIfNull(tournamentFlowService);
        ArgumentNullException.ThrowIfNull(bettingSessionService);
        ArgumentNullException.ThrowIfNull(goHome);
        ArgumentNullException.ThrowIfNull(showHistory);

        var bracket = tournamentFlowService.CurrentBracket ?? throw new InvalidOperationException("The tournament has not started yet.");
        var championName = bracket.Teams[bracket.ChampionTeamId!.Value].Name;

        Heading = $"{championName} won the tournament";
        TeamPodium =
        [
            new PodiumEntryViewModel(1, bracket.Teams[bracket.ChampionTeamId.Value].Name, "Champion"),
            new PodiumEntryViewModel(2, bracket.Teams[bracket.RunnerUpTeamId!.Value].Name, "Runner-up"),
            new PodiumEntryViewModel(3, bracket.Teams[bracket.ThirdPlaceTeamId!.Value].Name, "Third place")
        ];
        BettorPodium = bettingSessionService.GetLeaderboard()
            .Take(3)
            .Select((entry, index) => new PodiumEntryViewModel(index + 1, entry.Username, $"{entry.TournamentBalance} balance"))
            .ToArray();
        HomeCommand = new RelayCommand(goHome);
        ViewHistoryCommand = new RelayCommand(showHistory);
    }

    public IReadOnlyList<PodiumEntryViewModel> BettorPodium { get; }

    public string Heading { get; }

    public IRelayCommand HomeCommand { get; }

    public IReadOnlyList<PodiumEntryViewModel> TeamPodium { get; }

    public IRelayCommand ViewHistoryCommand { get; }
}