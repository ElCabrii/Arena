using System.Globalization;
using Arena.Core.Betting;
using Arena.Core.Evolution;
using Arena.Core.Lobbies;
using Arena.Core.Players;
using Arena.Core.Tournaments;
using Arena.Infrastructure.Multiplayer;

namespace Arena.App.Services;

public sealed class LobbySessionService
{
    private IMultiplayerSessionTransport? clientTransport;
    private MultiplayerClientSessionService? clientSessionService;
    private MultiplayerHostSessionCoordinator? hostSessionCoordinator;
    private IMultiplayerSessionTransport? hostTransport;

    public UserProfile? CurrentUser { get; private set; }

    public Lobby? CurrentLobby { get; private set; }

    public HostSessionSnapshot? CurrentRemoteSnapshot { get; private set; }

    public bool IsHost { get; private set; }

    public bool IsRemoteSessionActive => CurrentRemoteSnapshot is not null;

    public MultiplayerSessionMode SessionMode { get; private set; } = MultiplayerSessionMode.LocalMock;

    public Lobby CreateHostSession(string username, MultiplayerSessionMode mode = MultiplayerSessionMode.LiteNetLibHost)
    {
        ValidateUsername(username);

        DisposeRemoteResources();

        var host = new UserProfile(Guid.NewGuid(), username.Trim());
        var lobby = new Lobby(Guid.NewGuid(), CreateJoinCode(), host);

        foreach (var team in DemoDataFactory.CreateSeededTeams())
        {
            lobby.AddTeam(team);
        }

        foreach (var spectator in DemoDataFactory.CreateSpectators())
        {
            lobby.AddSpectator(spectator);
        }

        CurrentUser = host;
        CurrentLobby = lobby;
        IsHost = true;

        hostSessionCoordinator = new MultiplayerHostSessionCoordinator(
            host,
            lobby.JoinCode,
            lobby.Teams,
            new TournamentBracketService(),
            evolutionPhaseService: new EvolutionPhaseService(),
            betSettlementService: new BetSettlementService());

        if (mode == MultiplayerSessionMode.LiteNetLibHost)
        {
            hostTransport = new LiteNetLibMultiplayerSessionTransport(new LiteNetLibTransportOptions
            {
                Mode = LiteNetLibTransportMode.Host,
                ListenPort = 18001
            });
        }
        else
        {
            hostTransport = new InMemoryMultiplayerSessionTransport();
        }

        hostTransport.RegisterHost(hostSessionCoordinator);

        hostSessionCoordinator.SnapshotUpdated += (_, snapshot) =>
        {
            CurrentRemoteSnapshot = snapshot;
            ApplyRemoteSnapshotToLobby(snapshot);
        };

        CurrentRemoteSnapshot = hostSessionCoordinator.GetSnapshot(hostSessionCoordinator.HostParticipantId);
        SessionMode = mode;

        return lobby;
    }

    public IReadOnlyList<UserProfile> GetTournamentSpectators()
    {
        if (CurrentLobby is null)
        {
            return Array.Empty<UserProfile>();
        }

        return CurrentLobby.Spectators
            .Append(CurrentLobby.Host)
            .DistinctBy(profile => profile.Id)
            .ToArray();
    }

    public Lobby JoinLobby(string username, string joinCode, JoinRole role)
    {
        ValidateUsername(username);

        if (CurrentRemoteSnapshot is not null)
        {
            throw new InvalidOperationException("A multiplayer session is already active for this app instance.");
        }

        if (CurrentLobby is null)
        {
            return JoinRemoteLobby(username, joinCode, role, "127.0.0.1", 18001, MultiplayerSessionMode.InMemoryHostAuthoritative);
        }

        if (!string.Equals(CurrentLobby.JoinCode, joinCode?.Trim(), StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The entered join code does not match the active local lobby.");
        }

        if (role == JoinRole.Player)
        {
            throw new InvalidOperationException("Phase 2 demo lobbies already use seeded teams, so player joins are unavailable.");
        }

        var user = new UserProfile(Guid.NewGuid(), username.Trim());
        CurrentLobby.AddSpectator(user);
        CurrentUser = user;
        IsHost = false;

        return CurrentLobby;
    }

    public Lobby JoinRemoteLobby(
        string username,
        string joinCode,
        JoinRole role,
        string hostAddress,
        int hostPort,
        MultiplayerSessionMode mode)
    {
        ValidateUsername(username);

        if (string.IsNullOrWhiteSpace(joinCode))
        {
            throw new ArgumentException("Join code is required.", nameof(joinCode));
        }

        DisposeClientResources();

        clientTransport = mode switch
        {
            MultiplayerSessionMode.InMemoryHostAuthoritative => hostTransport ?? throw new InvalidOperationException("No in-memory host is active in this app instance."),
            MultiplayerSessionMode.LiteNetLibClient => new LiteNetLibMultiplayerSessionTransport(
                new LiteNetLibTransportOptions
                {
                    Mode = LiteNetLibTransportMode.Client,
                    HostAddress = string.IsNullOrWhiteSpace(hostAddress) ? "127.0.0.1" : hostAddress.Trim(),
                    HostPort = hostPort
                }),
            _ => throw new InvalidOperationException("Remote join requires an in-memory or LiteNetLib mode.")
        };

        clientSessionService = new MultiplayerClientSessionService(clientTransport);
        var response = clientSessionService.Join(username, joinCode.Trim(), ToSessionRole(role));
        if (!response.Accepted || response.Snapshot is null)
        {
            throw new InvalidOperationException(response.RejectionReason ?? "Remote join failed.");
        }

        clientSessionService.SnapshotUpdated += (_, snapshot) =>
        {
            CurrentRemoteSnapshot = snapshot;
            ApplyRemoteSnapshotToLobby(snapshot);
        };

        CurrentRemoteSnapshot = response.Snapshot;
        SessionMode = mode;
        IsHost = false;

        var participant = response.Snapshot.Participants.Single(entry => entry.ParticipantId == response.ParticipantId!.Value);
        CurrentUser = new UserProfile(participant.ParticipantId, participant.Username);
        CurrentLobby = BuildLobbyFromSnapshot(response.Snapshot);
        ApplyRemoteSnapshotToLobby(response.Snapshot);
        return CurrentLobby;
    }

    public SessionCommandResult StartRemoteTournament()
    {
        if (hostSessionCoordinator is null)
        {
            return SessionCommandResult.Failed("No local host session is active.");
        }

        var envelope = new SessionEnvelope(
            hostSessionCoordinator.SessionId,
            hostSessionCoordinator.JoinCode,
            hostSessionCoordinator.HostParticipantId,
            1,
            DateTimeOffset.UtcNow,
            new StartTournamentCommandPayload());

        var result = hostSessionCoordinator.HandleEnvelope(envelope);
        if (result.Succeeded)
        {
            CurrentRemoteSnapshot = hostSessionCoordinator.GetSnapshot(hostSessionCoordinator.HostParticipantId);
        }

        return result;
    }

    public SessionCommandResult PlaceRemoteBet(string matchId, Guid predictedWinnerTeamId, int amount)
    {
        if (clientSessionService is null)
        {
            return SessionCommandResult.Failed("No remote client session is active.");
        }

        return clientSessionService.PlaceBet(matchId, predictedWinnerTeamId, amount);
    }

    public SessionCommandResult SubmitRemoteEvolution(Guid teamId, IEnumerable<SessionEvolutionChoiceSnapshot> choices)
    {
        if (clientSessionService is null)
        {
            return SessionCommandResult.Failed("No remote client session is active.");
        }

        return clientSessionService.SubmitEvolution(teamId, choices);
    }

    public SessionCommandResult SendRemoteCombatInput(long inputSequence, float meleeMoveX, float meleeMoveY, float rangedMoveX, float rangedMoveY)
    {
        if (clientSessionService is null)
        {
            return SessionCommandResult.Failed("No remote client session is active.");
        }

        return clientSessionService.SendCombatInput(inputSequence, meleeMoveX, meleeMoveY, rangedMoveX, rangedMoveY);
    }

    public Lobby RequireCurrentLobby()
    {
        return CurrentLobby ?? throw new InvalidOperationException("No lobby is active in the current session.");
    }

    private static string CreateJoinCode()
    {
        return Random.Shared.Next(1000, 10000).ToString(CultureInfo.InvariantCulture);
    }

    private static void ValidateUsername(string username)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new ArgumentException("Username is required.", nameof(username));
        }
    }

    private static SessionParticipantRole ToSessionRole(JoinRole role)
    {
        return role == JoinRole.Player ? SessionParticipantRole.Player : SessionParticipantRole.Spectator;
    }

    private static Lobby BuildLobbyFromSnapshot(HostSessionSnapshot snapshot)
    {
        var host = snapshot.Participants.FirstOrDefault(participant => participant.Role == SessionParticipantRole.Host)
            ?? throw new InvalidOperationException("The remote snapshot is missing the host participant.");

        var lobby = new Lobby(Guid.NewGuid(), snapshot.JoinCode, new UserProfile(host.ParticipantId, host.Username));

        foreach (var team in snapshot.Teams)
        {
            lobby.AddTeam(
                new Team(
                    team.TeamId,
                    team.TeamName,
                    team.Players.Select(
                        player => new PlayerSlot(
                            new UserProfile(player.PlayerId, player.Username),
                            player.Role,
                            player.CurrentAbilityId))));
        }

        foreach (var spectator in snapshot.Participants
                     .Where(participant => participant.Role == SessionParticipantRole.Spectator && participant.IsConnected)
                     .OrderBy(participant => participant.Username, StringComparer.Ordinal))
        {
            lobby.AddSpectator(new UserProfile(spectator.ParticipantId, spectator.Username));
        }

        return lobby;
    }

    private void ApplyRemoteSnapshotToLobby(HostSessionSnapshot snapshot)
    {
        if (CurrentLobby is null)
        {
            return;
        }

        var knownSpectatorIds = CurrentLobby.Spectators.Select(spectator => spectator.Id).ToHashSet();
        foreach (var spectator in snapshot.Participants
                     .Where(participant => participant.Role == SessionParticipantRole.Spectator && participant.IsConnected))
        {
            if (knownSpectatorIds.Contains(spectator.ParticipantId))
            {
                continue;
            }

            CurrentLobby.AddSpectator(new UserProfile(spectator.ParticipantId, spectator.Username));
        }
    }

    private void DisposeClientResources()
    {
        clientSessionService?.Dispose();

        if (clientTransport is IDisposable disposableTransport && !ReferenceEquals(clientTransport, hostTransport))
        {
            disposableTransport.Dispose();
        }

        clientSessionService = null;
        clientTransport = null;
    }

    private void DisposeRemoteResources()
    {
        DisposeClientResources();

        if (hostTransport is IDisposable disposableHostTransport)
        {
            disposableHostTransport.Dispose();
        }

        hostTransport = null;
        hostSessionCoordinator = null;
        CurrentRemoteSnapshot = null;
        SessionMode = MultiplayerSessionMode.LocalMock;
    }
}