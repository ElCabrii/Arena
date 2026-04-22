using CommunityToolkit.Mvvm.ComponentModel;
using Arena.App.Models;
using Arena.App.Services;
using Arena.Combat;
using Arena.Core.Betting;
using Arena.Core.Evolution;
using Arena.Core.Tournaments;

namespace Arena.App.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    private readonly BettingSessionService bettingSessionService;
    private readonly CombatSessionService combatSessionService;
    private readonly List<GameHistoryRecord> historyRecords;
    private readonly LobbySessionService lobbySessionService;
    private readonly TournamentFlowService tournamentFlowService;
    private bool tournamentHistoryCaptured;

    public MainWindowViewModel()
    {
        lobbySessionService = new LobbySessionService();
        tournamentFlowService = new TournamentFlowService(new TournamentBracketService(), new EvolutionPhaseService());
        bettingSessionService = new BettingSessionService(new BetSettlementService());
        combatSessionService = new CombatSessionService(tournamentFlowService, new CombatMatchRunner());
        historyRecords = new List<GameHistoryRecord>(DemoDataFactory.CreateSampleHistory());

        ShowHome();
    }

    public string Title => "ARENA";

    [ObservableProperty]
    private ViewModelBase currentPage = null!;

    private void CreateHostSession(string username)
    {
        try
        {
            tournamentFlowService.Reset();
            bettingSessionService.Reset();
            tournamentHistoryCaptured = false;

            lobbySessionService.CreateHostSession(username);
            ShowHostLobby("Local host session created. Eight demo teams are seeded and ready.");
        }
        catch (Exception exception)
        {
            ShowHome(username, exception.Message);
        }
    }

    private void EnsureTournamentHistoryCaptured()
    {
        if (tournamentHistoryCaptured || tournamentFlowService.CurrentBracket?.IsCompleted != true)
        {
            return;
        }

        var bracket = tournamentFlowService.CurrentBracket;
        var championName = bracket!.Teams[bracket.ChampionTeamId!.Value].Name;
        var runnerUpName = bracket.Teams[bracket.RunnerUpTeamId!.Value].Name;
        var thirdPlaceName = bracket.ThirdPlaceTeamId.HasValue
            ? bracket.Teams[bracket.ThirdPlaceTeamId.Value].Name
            : "Pending";
        var topBettor = bettingSessionService.GetLeaderboard().FirstOrDefault();
        var topBettorName = topBettor?.Username ?? "No bettors";
        var topBettorBalance = topBettor?.TournamentBalance ?? bettingSessionService.StartingBalance;
        var joinCode = lobbySessionService.CurrentLobby?.JoinCode ?? "0000";

        historyRecords.Insert(
            0,
            new GameHistoryRecord(
                DateTimeOffset.Now,
                championName,
                runnerUpName,
                thirdPlaceName,
                topBettorName,
                topBettorBalance,
                $"Local demo lobby {joinCode}"));

        tournamentHistoryCaptured = true;
    }

    private void HandleRoundResolved(string? statusMessage = null)
    {
        if (tournamentFlowService.CurrentBracket?.IsCompleted == true)
        {
            ShowFinalPodium();
            return;
        }

        if (tournamentFlowService.HasPendingEvolution)
        {
            ShowEvolutionPhase(statusMessage);
            return;
        }

        ShowBracket(statusMessage ?? "Round resolved. Select the next ready match.");
    }
    private void HandleCombatCompleted(CombatRoundResult combatResult)
    {
        try
        {
            var result = tournamentFlowService.ResolveMatch(combatResult.MatchId, combatResult.WinnerTeamId);
            bettingSessionService.SettleMatch(combatResult.MatchId, result.WinnerTeamId);

            var winnerName = tournamentFlowService.GetTeam(result.WinnerTeamId).Name;
            var resolutionText = combatResult.VictoryReason == CombatVictoryReason.Elimination ? "elimination" : "timeout";
            HandleRoundResolved($"{winnerName} won by {resolutionText} after {Math.Ceiling(combatResult.Duration.TotalSeconds)} seconds.");
        }
        catch (Exception exception)
        {
            ShowBracket(exception.Message);
        }
    }


    private void JoinLobby(string username, string joinCode, JoinRole role)
    {
        try
        {
            lobbySessionService.JoinLobby(username, joinCode, role);

            if (tournamentFlowService.HasTournamentStarted)
            {
                bettingSessionService.RegisterSpectator(lobbySessionService.CurrentUser!);
                ShowBracket("Joined the live tournament as a spectator.");
                return;
            }

            ShowHostLobby("Joined the local lobby as a spectator.");
        }
        catch (Exception exception)
        {
            CurrentPage = new JoinLobbyViewModel(
                username,
                lobbySessionService.CurrentLobby?.JoinCode,
                JoinLobby,
                () => ShowHome(username),
                exception.Message);
        }
    }

    private void OpenMatch(string matchId)
    {
        CurrentPage = new SpectatorPanelViewModel(
            lobbySessionService,
            tournamentFlowService,
            bettingSessionService,
            matchId,
            () => ShowCombatRound(matchId),
            () => ShowBracket());
    }

    private void ShowBracket(string? statusMessage = null)
    {
        CurrentPage = new BracketOverviewViewModel(
            lobbySessionService,
            tournamentFlowService,
            statusMessage,
            OpenMatch,
            ShowHistory,
            () => ShowHome(lobbySessionService.CurrentUser?.Username));
    }

    private void ShowCombatRound(string matchId)
    {
        CurrentPage = new CombatRoundViewModel(
            combatSessionService,
            matchId,
            HandleCombatCompleted,
            () => OpenMatch(matchId));
    }

    private void ShowEvolutionPhase(string? postEvolutionStatusMessage = null)
    {
        CurrentPage = new EvolutionPhaseViewModel(
            tournamentFlowService,
            () => ShowBracket(postEvolutionStatusMessage ?? "Evolution locked in. The next match is ready."));
    }

    private void ShowFinalPodium()
    {
        EnsureTournamentHistoryCaptured();
        CurrentPage = new FinalPodiumViewModel(
            tournamentFlowService,
            bettingSessionService,
            () => ShowHome(lobbySessionService.CurrentUser?.Username, "Tournament complete. You can start a new local run or review history."),
            ShowHistory);
    }

    private void ShowHistory()
    {
        CurrentPage = new GameHistoryViewModel(historyRecords, () => ShowHome(lobbySessionService.CurrentUser?.Username));
    }

    private void ShowHome(string? username = null, string? statusMessage = null)
    {
        CurrentPage = new HomeViewModel(
            username ?? lobbySessionService.CurrentUser?.Username ?? string.Empty,
            statusMessage,
            CreateHostSession,
            ShowJoinLobby,
            ShowHistory,
            () => Environment.Exit(0));
    }

    private void ShowHostLobby(string? statusMessage = null)
    {
        CurrentPage = new HostLobbyViewModel(
            lobbySessionService,
            StartTournament,
            () => ShowHome(lobbySessionService.CurrentUser?.Username),
            statusMessage);
    }

    private void ShowJoinLobby(string username)
    {
        CurrentPage = new JoinLobbyViewModel(
            username,
            lobbySessionService.CurrentLobby?.JoinCode,
            JoinLobby,
            () => ShowHome(username));
    }

    private void StartTournament()
    {
        try
        {
            var lobby = lobbySessionService.RequireCurrentLobby();
            tournamentFlowService.StartTournament(lobby.Teams);
            bettingSessionService.InitializeTournament(lobbySessionService.GetTournamentSpectators());
            tournamentHistoryCaptured = false;
            ShowBracket("Tournament started. Select a ready match to place bets and launch the combat round.");
        }
        catch (Exception exception)
        {
            ShowHostLobby(exception.Message);
        }
    }
}