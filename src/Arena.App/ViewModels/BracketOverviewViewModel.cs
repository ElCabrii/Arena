using CommunityToolkit.Mvvm.Input;
using Arena.App.Services;
using Arena.Core.Tournaments;

namespace Arena.App.ViewModels;

public sealed class BracketOverviewViewModel : ViewModelBase
{
    public BracketOverviewViewModel(
        LobbySessionService lobbySessionService,
        TournamentFlowService tournamentFlowService,
        string? statusMessage,
        Action<string> openMatch,
        Action showHistory,
        Action goHome)
    {
        ArgumentNullException.ThrowIfNull(lobbySessionService);
        ArgumentNullException.ThrowIfNull(tournamentFlowService);
        ArgumentNullException.ThrowIfNull(openMatch);
        ArgumentNullException.ThrowIfNull(showHistory);
        ArgumentNullException.ThrowIfNull(goHome);

        var lobby = lobbySessionService.RequireCurrentLobby();
        var bracket = tournamentFlowService.CurrentBracket ?? throw new InvalidOperationException("The tournament has not started yet.");

        Heading = $"Tournament {lobby.JoinCode}";
        StatusMessage = statusMessage ?? "Select a ready match to place bets and launch the combat round.";
        PendingEvolutionMessage = tournamentFlowService.HasPendingEvolution
            ? $"Evolution locked: {string.Join(", ", tournamentFlowService.PendingEvolutionTeams.Select(team => team.Name))}"
            : "No pending evolution gates are blocking the bracket.";
        ReadyMatches = tournamentFlowService.GetReadyMatches()
            .Select(match => new MatchCardViewModel(bracket, match, openMatch, false))
            .ToArray();
        Matches = tournamentFlowService.GetOrderedMatches()
            .Select(match => new MatchCardViewModel(bracket, match, openMatch, tournamentFlowService.HasPendingEvolution))
            .ToArray();
        Standings = bracket.TeamStates.Values
            .OrderByDescending(state => state.Status)
            .ThenBy(state => state.LossCount)
            .ThenBy(state => state.Seed)
            .Select(state => new TeamStandingViewModel(bracket.Teams[state.TeamId], state))
            .ToArray();

        HasReadyMatches = ReadyMatches.Count > 0;
        NoReadyMatches = !HasReadyMatches;
        HomeCommand = new RelayCommand(goHome);
        ViewHistoryCommand = new RelayCommand(showHistory);
    }

    public string Heading { get; }

    public bool HasReadyMatches { get; }

    public bool NoReadyMatches { get; }

    public IRelayCommand HomeCommand { get; }

    public IReadOnlyList<MatchCardViewModel> Matches { get; }

    public string PendingEvolutionMessage { get; }

    public IReadOnlyList<MatchCardViewModel> ReadyMatches { get; }

    public string StatusMessage { get; }

    public IReadOnlyList<TeamStandingViewModel> Standings { get; }

    public IRelayCommand ViewHistoryCommand { get; }
}