using CommunityToolkit.Mvvm.ComponentModel;
using Arena.App.Models;
using Arena.App.Services;
using Arena.Combat;
using Arena.Core.Betting;
using Arena.Core.Evolution;
using Arena.Core.Tournaments;
using Arena.Infrastructure.Persistence;
using System.Text.Json;

namespace Arena.App.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    private readonly BettingSessionService bettingSessionService;
    private readonly CombatSessionService combatSessionService;
    private readonly ITournamentHistoryRepository historyRepository;
    private readonly LobbySessionService lobbySessionService;
    private readonly string persistenceStatusMessage;
    private readonly TournamentFlowService tournamentFlowService;
    private bool tournamentHistoryCaptured;

    public MainWindowViewModel()
    {
        lobbySessionService = new LobbySessionService();
        tournamentFlowService = new TournamentFlowService(new TournamentBracketService(), new EvolutionPhaseService());
        bettingSessionService = new BettingSessionService(new BetSettlementService());
        combatSessionService = new CombatSessionService(tournamentFlowService, new CombatMatchRunner());
        historyRepository = CreateHistoryRepository(out persistenceStatusMessage);
        SeedSampleHistoryIfEmpty();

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
        var summaryText = $"Local demo lobby {joinCode}";

        var summaryPayload = JsonSerializer.Serialize(
            new
            {
                JoinCode = joinCode,
                Champion = championName,
                RunnerUp = runnerUpName,
                ThirdPlace = thirdPlaceName,
                TopBettor = new { Name = topBettorName, Balance = topBettorBalance }
            });

        historyRepository.Save(
            new TournamentHistoryEntry(
                bracket.Id,
                DateTimeOffset.Now,
                championName,
                runnerUpName,
                thirdPlaceName,
                topBettorName,
                topBettorBalance,
                summaryText,
                summaryPayload));

            historyRepository.SaveMatchDetails(bracket.Id, BuildMatchEntries(bracket));
            historyRepository.SaveBettorStandings(bracket.Id, BuildBettorStandingEntries(bracket.Id));

            var users = BuildPersistedUsers().ToArray();
            historyRepository.UpsertUsers(users);
            historyRepository.SaveTournamentUsers(bracket.Id, users.Select(user => user.UserId));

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


    private void JoinLobby(string username, string joinCode, JoinRole role, string hostAddress, int hostPort, MultiplayerSessionMode sessionMode)
    {
        try
        {
            if (sessionMode == MultiplayerSessionMode.LocalMock)
            {
                lobbySessionService.JoinLobby(username, joinCode, role);
            }
            else
            {
                lobbySessionService.JoinRemoteLobby(username, joinCode, role, hostAddress, hostPort, sessionMode);
            }

            if (tournamentFlowService.HasTournamentStarted)
            {
                bettingSessionService.RegisterSpectator(lobbySessionService.CurrentUser!);
                ShowBracket("Joined the live tournament as a spectator.");
                return;
            }

            ShowHostLobby("Joined the host-authoritative lobby session.");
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
        CurrentPage = new GameHistoryViewModel(
            historyRepository.GetRecent(50).Select(ToGameHistoryRecordWithDetails),
            () => ShowHome(lobbySessionService.CurrentUser?.Username));
    }

    private void ShowHome(string? username = null, string? statusMessage = null)
    {
        CurrentPage = new HomeViewModel(
            username ?? lobbySessionService.CurrentUser?.Username ?? string.Empty,
            ComposeStatusMessage(statusMessage),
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
            lobbySessionService.CurrentRemoteSnapshot,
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
            if (lobbySessionService.IsRemoteSessionActive && lobbySessionService.IsHost)
            {
                var remoteStart = lobbySessionService.StartRemoteTournament();
                if (!remoteStart.Succeeded)
                {
                    throw new InvalidOperationException(remoteStart.Message);
                }
            }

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

    private static ITournamentHistoryRepository CreateHistoryRepository(out string statusMessage)
    {
        var connectionString = Environment.GetEnvironmentVariable("ARENA_POSTGRES_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            statusMessage = "Persistence mode: in-memory history (ARENA_POSTGRES_CONNECTION is not set).";
            return new InMemoryTournamentHistoryRepository();
        }

        try
        {
            var postgresRepository = new PostgresTournamentHistoryRepository(connectionString);
            postgresRepository.EnsureCreated();
            statusMessage = "Persistence mode: PostgreSQL storage is active.";
            return postgresRepository;
        }
        catch (Exception exception)
        {
            statusMessage = $"Persistence mode: in-memory fallback after PostgreSQL setup failure ({exception.Message}).";
            return new InMemoryTournamentHistoryRepository();
        }
    }

    private void SeedSampleHistoryIfEmpty()
    {
        if (historyRepository.GetRecent(1).Count > 0)
        {
            return;
        }

        foreach (var sample in DemoDataFactory.CreateSampleHistory())
        {
            historyRepository.Save(ToHistoryEntry(sample));
        }
    }

    private static TournamentHistoryEntry ToHistoryEntry(GameHistoryRecord record)
    {
        return new TournamentHistoryEntry(
            record.TournamentId,
            record.CompletedAt,
            record.ChampionTeamName,
            record.RunnerUpTeamName,
            record.ThirdPlaceTeamName,
            record.TopBettorName,
            record.TopBettorBalance,
            record.TournamentSummary,
            JsonSerializer.Serialize(record));
    }

    private GameHistoryRecord ToGameHistoryRecordWithDetails(TournamentHistoryEntry entry)
    {
        var matchSummaries = historyRepository.GetMatchDetails(entry.TournamentId)
            .Select(match => $"{match.Side} R{match.Round}: {match.WinnerTeamName} def. {match.LoserTeamName}")
            .ToArray();
        var bettorStandings = historyRepository.GetBettorStandings(entry.TournamentId)
            .Select(standing => $"{standing.Rank}. {standing.Username} ({standing.FinalBalance})")
            .ToArray();
        var participantUsers = historyRepository.GetTournamentUsers(entry.TournamentId)
            .Select(user => user.Username)
            .ToArray();

        return new GameHistoryRecord(
            entry.TournamentId,
            entry.CompletedAt,
            entry.ChampionTeamName,
            entry.RunnerUpTeamName,
            entry.ThirdPlaceTeamName,
            entry.TopBettorName,
            entry.TopBettorBalance,
            entry.TournamentSummary,
            matchSummaries,
            bettorStandings,
            participantUsers);
    }

    private IEnumerable<TournamentMatchEntry> BuildMatchEntries(TournamentBracket bracket)
    {
        return bracket.Matches.Values
            .OrderBy(match => match.Sequence)
            .Select(
                match =>
                {
                    var teamAName = match.TeamAId.HasValue && bracket.Teams.TryGetValue(match.TeamAId.Value, out var teamA)
                        ? teamA.Name
                        : "Pending";
                    var teamBName = match.TeamBId.HasValue && bracket.Teams.TryGetValue(match.TeamBId.Value, out var teamB)
                        ? teamB.Name
                        : "Pending";
                    var winnerName = match.Result is not null && bracket.Teams.TryGetValue(match.Result.WinnerTeamId, out var winner)
                        ? winner.Name
                        : "Pending";
                    var loserName = match.Result is not null && bracket.Teams.TryGetValue(match.Result.LoserTeamId, out var loser)
                        ? loser.Name
                        : "Pending";

                    return new TournamentMatchEntry(
                        bracket.Id,
                        match.Id,
                        match.Side,
                        match.Round,
                        match.Sequence,
                        teamAName,
                        teamBName,
                        winnerName,
                        loserName,
                        match.Result?.CompletedAt);
                });
    }

    private IEnumerable<TournamentBettorStandingEntry> BuildBettorStandingEntries(Guid tournamentId)
    {
        return bettingSessionService.GetLeaderboard()
            .Select(
                (entry, index) => new TournamentBettorStandingEntry(
                    tournamentId,
                    entry.SpectatorId,
                    entry.Username,
                    entry.TournamentBalance,
                    index + 1));
    }

    private IEnumerable<PersistedUserEntry> BuildPersistedUsers()
    {
        var lobby = lobbySessionService.CurrentLobby;
        if (lobby is null)
        {
            return Array.Empty<PersistedUserEntry>();
        }

        var bettorBalanceById = bettingSessionService.GetLeaderboard()
            .ToDictionary(entry => entry.SpectatorId, entry => entry.TournamentBalance);
        var capturedAt = DateTimeOffset.UtcNow;

        return lobby.Teams
            .SelectMany(team => team.Players.Select(player => player.Profile))
            .Append(lobby.Host)
            .Concat(lobby.Spectators)
            .DistinctBy(profile => profile.Id)
            .Select(
                profile => new PersistedUserEntry(
                    profile.Id,
                    profile.Username,
                    Math.Max(profile.TotalBettorScore, bettorBalanceById.GetValueOrDefault(profile.Id, profile.TotalBettorScore)),
                    capturedAt));
    }

    private string ComposeStatusMessage(string? statusMessage)
    {
        if (string.IsNullOrWhiteSpace(statusMessage))
        {
            return persistenceStatusMessage;
        }

        return $"{statusMessage} {persistenceStatusMessage}";
    }
}