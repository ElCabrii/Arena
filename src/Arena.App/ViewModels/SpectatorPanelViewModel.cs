using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Arena.App.Services;

namespace Arena.App.ViewModels;

public sealed partial class SpectatorPanelViewModel : ViewModelBase
{
    private readonly Action backToBracket;
    private readonly BettingSessionService bettingSessionService;
    private readonly Action launchCombat;
    private readonly LobbySessionService lobbySessionService;
    private readonly string matchId;
    private readonly TournamentFlowService tournamentFlowService;

    public SpectatorPanelViewModel(
        LobbySessionService lobbySessionService,
        TournamentFlowService tournamentFlowService,
        BettingSessionService bettingSessionService,
        string matchId,
        Action launchCombat,
        Action backToBracket)
    {
        this.lobbySessionService = lobbySessionService ?? throw new ArgumentNullException(nameof(lobbySessionService));
        this.tournamentFlowService = tournamentFlowService ?? throw new ArgumentNullException(nameof(tournamentFlowService));
        this.bettingSessionService = bettingSessionService ?? throw new ArgumentNullException(nameof(bettingSessionService));
        this.matchId = string.IsNullOrWhiteSpace(matchId) ? throw new ArgumentException("Match id is required.", nameof(matchId)) : matchId.Trim();
        this.launchCombat = launchCombat ?? throw new ArgumentNullException(nameof(launchCombat));
        this.backToBracket = backToBracket ?? throw new ArgumentNullException(nameof(backToBracket));

        var match = tournamentFlowService.GetMatch(this.matchId);
        if (!match.TeamAId.HasValue || !match.TeamBId.HasValue)
        {
            throw new InvalidOperationException("The selected match does not have both participants assigned yet.");
        }

        MatchTitle = $"{tournamentFlowService.GetTeam(match.TeamAId.Value).Name} vs {tournamentFlowService.GetTeam(match.TeamBId.Value).Name}";
        MatchSubtitle = $"{match.Id} · {match.Side} · Round {match.Round}";
        StatusMessage = "Place a pooled bet, then launch the combat round.";
        TeamOptions =
        [
            new TeamChoiceViewModel(match.TeamAId.Value, tournamentFlowService.GetTeam(match.TeamAId.Value).Name),
            new TeamChoiceViewModel(match.TeamBId.Value, tournamentFlowService.GetTeam(match.TeamBId.Value).Name)
        ];

        SelectedWinner = TeamOptions[0];
        Spectators = new ObservableCollection<SpectatorChoiceViewModel>();
        ActiveBets = new ObservableCollection<BetTicketViewModel>();
        Leaderboard = new ObservableCollection<LeaderboardEntryViewModel>();
        BackCommand = new RelayCommand(GoBack);
        LaunchCombatCommand = new RelayCommand(LaunchCombat);
        PlaceBetCommand = new RelayCommand(PlaceBet);

        bettingSessionService.EnsureMockBets(this.matchId, TeamOptions[0].TeamId, TeamOptions[1].TeamId, lobbySessionService.CurrentUser?.Id);
        Refresh();
    }

    public ObservableCollection<BetTicketViewModel> ActiveBets { get; }

    public IRelayCommand BackCommand { get; }

    [ObservableProperty]
    private string betAmount = "250";

    public IRelayCommand LaunchCombatCommand { get; }

    public ObservableCollection<LeaderboardEntryViewModel> Leaderboard { get; }

    public string MatchSubtitle { get; }

    public string MatchTitle { get; }

    public IRelayCommand PlaceBetCommand { get; }

    public ObservableCollection<SpectatorChoiceViewModel> Spectators { get; }

    [ObservableProperty]
    private SpectatorChoiceViewModel? selectedSpectator;

    [ObservableProperty]
    private TeamChoiceViewModel? selectedWinner;

    [ObservableProperty]
    private string statusMessage;

    public IReadOnlyList<TeamChoiceViewModel> TeamOptions { get; }

    private static void ReplaceCollection<TItem>(ObservableCollection<TItem> target, IEnumerable<TItem> items)
    {
        target.Clear();

        foreach (var item in items)
        {
            target.Add(item);
        }
    }

    partial void OnSelectedSpectatorChanged(SpectatorChoiceViewModel? value)
    {
        if (value is not null)
        {
            BetAmount = Math.Max(50, value.Balance / 4).ToString(CultureInfo.InvariantCulture);
        }
    }

    private void GoBack()
    {
        backToBracket();
    }

    private void PlaceBet()
    {
        if (SelectedSpectator is null || SelectedWinner is null)
        {
            StatusMessage = "Select both a spectator and a predicted winner before placing a bet.";
            return;
        }

        if (!int.TryParse(BetAmount, NumberStyles.Integer, CultureInfo.InvariantCulture, out var stake))
        {
            StatusMessage = "Bet amount must be a whole number.";
            return;
        }

        try
        {
            bettingSessionService.PlaceBet(SelectedSpectator.SpectatorId, matchId, SelectedWinner.TeamId, stake);
            StatusMessage = $"{SelectedSpectator.Username} backed {SelectedWinner.TeamName} for {stake} points.";
            Refresh();
        }
        catch (Exception exception)
        {
            StatusMessage = exception.Message;
        }
    }

    private void LaunchCombat()
    {
        StatusMessage = "Combat window launching.";
        launchCombat();
    }

    private void Refresh()
    {
        var leaderboard = bettingSessionService.GetLeaderboard();
        ReplaceCollection(
            Spectators,
            leaderboard.Select(entry => new SpectatorChoiceViewModel(entry.SpectatorId, entry.Username, entry.TournamentBalance)));

        SelectedSpectator ??= Spectators.FirstOrDefault(option => option.SpectatorId == lobbySessionService.CurrentUser?.Id) ?? Spectators.FirstOrDefault();
        SelectedWinner ??= TeamOptions[0];

        ReplaceCollection(
            ActiveBets,
            bettingSessionService.GetOpenBets(matchId)
                .Select(
                    bet => new BetTicketViewModel(
                        bettingSessionService.GetSpectatorName(bet.SpectatorId),
                        TeamOptions.Single(option => option.TeamId == bet.PredictedWinnerTeamId).TeamName,
                        bet.Amount)));

        ReplaceCollection(
            Leaderboard,
            leaderboard.Take(5)
                .Select((entry, index) => new LeaderboardEntryViewModel(index + 1, entry.Username, entry.TournamentBalance)));
    }

}