using System.Numerics;
using Arena.Core.Players;
using Arena.Core.Tournaments;
using Arena.Infrastructure.Multiplayer;

namespace Arena.Tests;

public sealed class MultiplayerSessionIntegrationTests
{
    [Fact]
    public void Join_WhenJoinCodeDoesNotExist_ReturnsRejectedResponse()
    {
        var client = new MultiplayerClientSessionService(new InMemoryMultiplayerSessionTransport());

        var response = client.Join("Rin", "9876", SessionParticipantRole.Spectator);

        Assert.False(response.Accepted);
        Assert.Equal("The entered join code is invalid.", response.RejectionReason);
    }

    [Fact]
    public void StartTournament_WhenIssuedBySpectator_ReturnsPermissionFailure()
    {
        var (transport, host) = CreateHostEnvironment();
        var spectatorClient = new MultiplayerClientSessionService(transport);

        var joinResponse = spectatorClient.Join("Ari", host.JoinCode, SessionParticipantRole.Spectator);
        Assert.True(joinResponse.Accepted);

        var result = spectatorClient.StartTournament();

        Assert.False(result.Succeeded);
        Assert.Equal("Only the host can start the tournament.", result.Message);
    }

    [Fact]
    public void StartTournament_WhenIssuedByHost_UpdatesConnectedClientSnapshot()
    {
        var (transport, host) = CreateHostEnvironment();
        var spectatorClient = new MultiplayerClientSessionService(transport);

        var joinResponse = spectatorClient.Join("Cyra", host.JoinCode, SessionParticipantRole.Spectator);
        Assert.True(joinResponse.Accepted);

        var result = StartTournamentAsHost(transport, host);

        Assert.True(result.Succeeded);
        Assert.NotNull(spectatorClient.CurrentSnapshot);
        Assert.Equal(SessionStage.TournamentInProgress, spectatorClient.CurrentSnapshot!.Stage);
        Assert.NotNull(spectatorClient.CurrentSnapshot.Bracket);
        Assert.NotEmpty(spectatorClient.CurrentSnapshot.Bracket!.ReadyMatchIds);
    }

    [Fact]
    public void Disconnect_InLobby_RemovesSpectatorFromHostSnapshot()
    {
        var (transport, host) = CreateHostEnvironment();
        var spectatorClient = new MultiplayerClientSessionService(transport);

        var joinResponse = spectatorClient.Join("Mira", host.JoinCode, SessionParticipantRole.Spectator);
        Assert.True(joinResponse.Accepted);

        var result = transport.Disconnect(host.JoinCode, joinResponse.ParticipantId!.Value, "Left lobby.");
        var snapshot = host.GetSnapshot(host.HostParticipantId);

        Assert.True(result.Succeeded);
        Assert.DoesNotContain(snapshot.Participants, participant => participant.ParticipantId == joinResponse.ParticipantId!.Value);
    }

    [Fact]
    public void Disconnect_InLobby_PreservesPlayerSpotForReconnect()
    {
        var (transport, host) = CreateHostEnvironment();
        var playerClient = new MultiplayerClientSessionService(transport);

        var joinResponse = playerClient.Join("Kane", host.JoinCode, SessionParticipantRole.Player);
        Assert.True(joinResponse.Accepted);

        var result = transport.Disconnect(host.JoinCode, joinResponse.ParticipantId!.Value, "Connection dropped.");
        var snapshot = host.GetSnapshot(host.HostParticipantId);
        var participant = Assert.Single(snapshot.Participants.Where(entry => entry.ParticipantId == joinResponse.ParticipantId));

        Assert.True(result.Succeeded);
        Assert.Equal(SessionParticipantRole.Player, participant.Role);
        Assert.False(participant.IsConnected);
    }

    [Fact]
    public void Reconnect_WhenPlayerTeamIsInActiveRound_RejoinsAsSpectatorUntilRoundEnds()
    {
        var (transport, host) = CreateHostEnvironment();
        var playerClient = new MultiplayerClientSessionService(transport);

        var joinResponse = playerClient.Join("Nami", host.JoinCode, SessionParticipantRole.Player);
        Assert.True(joinResponse.Accepted);

        Assert.True(StartTournamentAsHost(transport, host).Succeeded);

        var tournamentSnapshot = host.GetSnapshot(host.HostParticipantId);
        var openingMatch = Assert.Single(tournamentSnapshot.Bracket!.Matches.Where(match => match.MatchId == "W1"));
        var playerTeamId = openingMatch.TeamAId!.Value;

        Assert.True(host.AssignPlayerToTeam(joinResponse.ParticipantId!.Value, playerTeamId).Succeeded);
        Assert.True(host.BeginRound("W1").Succeeded);
        Assert.True(transport.Disconnect(host.JoinCode, joinResponse.ParticipantId!.Value, "Network drop.").Succeeded);

        var reconnectingClient = new MultiplayerClientSessionService(transport);
        var reconnectResponse = reconnectingClient.Join(
            "Nami",
            host.JoinCode,
            SessionParticipantRole.Player,
            joinResponse.ParticipantId);

        Assert.True(reconnectResponse.Accepted);
        Assert.True(reconnectResponse.Reconnected);

        var reconnectSnapshot = reconnectingClient.CurrentSnapshot!;
        var reconnectParticipant = Assert.Single(
            reconnectSnapshot.Participants.Where(participant => participant.ParticipantId == joinResponse.ParticipantId));

        Assert.Equal(SessionParticipantRole.Spectator, reconnectParticipant.Role);
        Assert.True(reconnectParticipant.IsRoundPlaySuspended);

        Assert.True(host.CompleteRound(playerTeamId).Succeeded);

        var postRoundSnapshot = reconnectingClient.RequestResync();
        var postRoundParticipant = Assert.Single(
            postRoundSnapshot.Participants.Where(participant => participant.ParticipantId == joinResponse.ParticipantId));

        Assert.Equal(SessionParticipantRole.Player, postRoundParticipant.Role);
        Assert.False(postRoundParticipant.IsRoundPlaySuspended);
    }

    [Fact]
    public void Reconnect_WhenPlayerTeamIsEliminated_RejoinsAsSpectator()
    {
        var (transport, host) = CreateHostEnvironment();
        var playerClient = new MultiplayerClientSessionService(transport);

        var joinResponse = playerClient.Join("Vera", host.JoinCode, SessionParticipantRole.Player);
        Assert.True(joinResponse.Accepted);

        Assert.True(StartTournamentAsHost(transport, host).Succeeded);

        var openingSnapshot = host.GetSnapshot(host.HostParticipantId);
        var w1 = Assert.Single(openingSnapshot.Bracket!.Matches.Where(match => match.MatchId == "W1"));
        var w2 = Assert.Single(openingSnapshot.Bracket.Matches.Where(match => match.MatchId == "W2"));

        var playerTeamId = w1.TeamBId!.Value;
        Assert.True(host.AssignPlayerToTeam(joinResponse.ParticipantId!.Value, playerTeamId).Succeeded);

        Assert.True(host.BeginRound("W1").Succeeded);
        Assert.True(host.CompleteRound(w1.TeamAId!.Value).Succeeded);
        Assert.True(SubmitDefaultEvolution(host, w1.TeamAId.Value).Succeeded);
        Assert.True(SubmitDefaultEvolution(host, w1.TeamBId.Value).Succeeded);
        Assert.True(transport.Disconnect(host.JoinCode, joinResponse.ParticipantId!.Value, "Dropped after round.").Succeeded);

        Assert.True(host.BeginRound("W2").Succeeded);
        Assert.True(host.CompleteRound(w2.TeamAId!.Value).Succeeded);
        Assert.True(SubmitDefaultEvolution(host, w2.TeamAId.Value).Succeeded);
        Assert.True(SubmitDefaultEvolution(host, w2.TeamBId.Value).Succeeded);

        var l1Snapshot = host.GetSnapshot(host.HostParticipantId);
        var l1 = Assert.Single(l1Snapshot.Bracket!.Matches.Where(match => match.MatchId == "L1"));
        var l1Winner = l1.TeamAId == playerTeamId ? l1.TeamBId!.Value : l1.TeamAId!.Value;

        Assert.True(host.BeginRound("L1").Succeeded);
        Assert.True(host.CompleteRound(l1Winner).Succeeded);

        var reconnectingClient = new MultiplayerClientSessionService(transport);
        var reconnectResponse = reconnectingClient.Join(
            "Vera",
            host.JoinCode,
            SessionParticipantRole.Player,
            joinResponse.ParticipantId);

        Assert.True(reconnectResponse.Accepted);

        var reconnectSnapshot = reconnectingClient.CurrentSnapshot!;
        var reconnectParticipant = Assert.Single(
            reconnectSnapshot.Participants.Where(participant => participant.ParticipantId == joinResponse.ParticipantId));

        Assert.Equal(SessionParticipantRole.Spectator, reconnectParticipant.Role);
        Assert.False(reconnectParticipant.IsRoundPlaySuspended);
    }

    [Fact]
    public void RoundFlow_WhenDrivenByHostAuthority_SynchronizesBettingCombatAndEvolution()
    {
        var (transport, host) = CreateHostEnvironment();
        var spectatorClient = new MultiplayerClientSessionService(transport);
        var teamAPlayerClient = new MultiplayerClientSessionService(transport);
        var teamBPlayerClient = new MultiplayerClientSessionService(transport);

        Assert.True(spectatorClient.Join("Mina", host.JoinCode, SessionParticipantRole.Spectator).Accepted);
        Assert.True(teamAPlayerClient.Join("Theo", host.JoinCode, SessionParticipantRole.Player).Accepted);
        Assert.True(teamBPlayerClient.Join("Uma", host.JoinCode, SessionParticipantRole.Player).Accepted);
        Assert.True(StartTournamentAsHost(transport, host).Succeeded);

        var openingSnapshot = spectatorClient.RequestResync();
        var openingMatch = Assert.Single(openingSnapshot.Bracket!.Matches.Where(match => match.MatchId == "W1"));

        Assert.True(teamAPlayerClient.AssignToTeam(openingMatch.TeamAId!.Value).Succeeded);
        Assert.True(teamBPlayerClient.AssignToTeam(openingMatch.TeamBId!.Value).Succeeded);
        Assert.True(spectatorClient.PlaceBet(openingMatch.MatchId, openingMatch.TeamAId.Value, 250).Succeeded);

        Assert.True(host.BeginRound(openingMatch.MatchId).Succeeded);

        var activeSnapshot = spectatorClient.RequestResync();
        Assert.NotNull(activeSnapshot.ActiveCombatSnapshot);
        Assert.Contains(activeSnapshot.OpenBets, bet => bet.MatchId == openingMatch.MatchId && bet.Amount == 250);
        Assert.Contains(activeSnapshot.Participants, participant => participant.ParticipantId == teamAPlayerClient.ParticipantId && participant.AssignedTeamRole.HasValue);
        Assert.Contains(activeSnapshot.Participants, participant => participant.ParticipantId == teamBPlayerClient.ParticipantId && participant.AssignedTeamRole.HasValue);
        Assert.Contains(activeSnapshot.ActiveCombatSnapshot!.TeamA.Fighters, fighter => fighter.IsPlayerControlled);
        Assert.Contains(activeSnapshot.ActiveCombatSnapshot.TeamB.Fighters, fighter => fighter.IsPlayerControlled);

        Assert.True(teamAPlayerClient.SendCombatInput(new Vector2(1f, 0f)).Succeeded);
        Assert.True(teamBPlayerClient.SendCombatInput(new Vector2(-1f, 0f)).Succeeded);

        var completed = SpinWait.SpinUntil(
            () =>
            {
                var snapshot = spectatorClient.RequestResync();
                return snapshot.ActiveCombatSnapshot is null && snapshot.PendingEvolutionTeamIds.Count == 2;
            },
            TimeSpan.FromSeconds(3));

        Assert.True(completed);

        var postRoundSnapshot = spectatorClient.CurrentSnapshot!;
        Assert.Empty(postRoundSnapshot.OpenBets.Where(bet => bet.MatchId == openingMatch.MatchId));
        Assert.Equal(2, postRoundSnapshot.PendingEvolutionTeamIds.Count);

        foreach (var pendingTeamId in postRoundSnapshot.PendingEvolutionTeamIds)
        {
            Assert.True(SubmitDefaultEvolution(host, pendingTeamId).Succeeded);
        }

        var postEvolutionSnapshot = spectatorClient.RequestResync();
        Assert.Empty(postEvolutionSnapshot.PendingEvolutionTeamIds);
        Assert.NotEmpty(postEvolutionSnapshot.Bracket!.ReadyMatchIds);
    }

    [Fact]
    public void DisconnectInactiveParticipants_WhenHeartbeatExpires_RemovesLobbySpectator()
    {
        var timeProvider = new MutableTimeProvider(DateTimeOffset.Parse("2026-04-22T12:00:00Z"));
        var (transport, host) = CreateHostEnvironment(timeProvider);
        var spectatorClient = new MultiplayerClientSessionService(transport);

        var joinResponse = spectatorClient.Join("Sora", host.JoinCode, SessionParticipantRole.Spectator);
        Assert.True(joinResponse.Accepted);

        timeProvider.Advance(TimeSpan.FromSeconds(31));
        var disconnected = host.DisconnectInactiveParticipants(TimeSpan.FromSeconds(30));
        var snapshot = host.GetSnapshot(host.HostParticipantId);

        Assert.Contains(joinResponse.ParticipantId!.Value, disconnected);
        Assert.DoesNotContain(snapshot.Participants, participant => participant.ParticipantId == joinResponse.ParticipantId!.Value);
    }

    [Fact]
    public void ShutdownHost_WhenClientIsConnected_RaisesClosedEventOnClient()
    {
        var (transport, host) = CreateHostEnvironment();
        var spectatorClient = new MultiplayerClientSessionService(transport);

        var joinResponse = spectatorClient.Join("Iris", host.JoinCode, SessionParticipantRole.Spectator);
        Assert.True(joinResponse.Accepted);

        var closeReason = string.Empty;
        spectatorClient.SessionClosed += (_, reason) => closeReason = reason;

        var result = transport.ShutdownHost(host.JoinCode, "Host shutdown.");

        Assert.True(result.Succeeded);
        Assert.Equal("Host shutdown.", closeReason);
        Assert.False(spectatorClient.IsConnected);
    }

    [Fact]
    public void FullRemoteRoundFlow_WhenUsingInMemoryTransport_ProcessesBetInputAndEvolution()
    {
        var (transport, host) = CreateHostEnvironment();
        var playerClient = new MultiplayerClientSessionService(transport);
        var spectatorWinningClient = new MultiplayerClientSessionService(transport);
        var spectatorLosingClient = new MultiplayerClientSessionService(transport);

        var playerJoin = playerClient.Join("PlayerOne", host.JoinCode, SessionParticipantRole.Player);
        var winningJoin = spectatorWinningClient.Join("SpectatorWin", host.JoinCode, SessionParticipantRole.Spectator);
        var losingJoin = spectatorLosingClient.Join("SpectatorLose", host.JoinCode, SessionParticipantRole.Spectator);

        Assert.True(playerJoin.Accepted);
        Assert.True(winningJoin.Accepted);
        Assert.True(losingJoin.Accepted);
        Assert.True(StartTournamentAsHost(transport, host).Succeeded);

        var snapshot = host.GetSnapshot(host.HostParticipantId);
        var openingMatch = Assert.Single(snapshot.Bracket!.Matches.Where(match => match.MatchId == "W1"));
        var playerTeamId = openingMatch.TeamAId!.Value;
        var enemyTeamId = openingMatch.TeamBId!.Value;

        Assert.True(playerClient.AssignPlayerToTeam(playerTeamId).Succeeded);
        Assert.True(spectatorWinningClient.PlaceBet("W1", playerTeamId, 200).Succeeded);
        Assert.True(spectatorLosingClient.PlaceBet("W1", enemyTeamId, 100).Succeeded);
        Assert.True(host.BeginRound("W1").Succeeded);

        SessionCombatStateSnapshot? combatSnapshot = null;
        playerClient.CombatStateUpdated += (_, update) => combatSnapshot = update;

        Assert.True(playerClient.SendCombatInput(1, 1f, 0f, 0f, -1f).Succeeded);
        Assert.True(host.CompleteRound(playerTeamId).Succeeded);

        var postRoundSnapshot = host.GetSnapshot(host.HostParticipantId);
        Assert.NotNull(combatSnapshot);
        Assert.Contains(playerTeamId, postRoundSnapshot.PendingEvolutionTeamIds);
        Assert.Empty(postRoundSnapshot.OpenBets);

        var teamPlayers = postRoundSnapshot.Teams.Single(team => team.TeamId == playerTeamId).Players;
        var evolutionChoices = teamPlayers
            .Select(player => new SessionEvolutionChoiceSnapshot(player.PlayerId, $"{player.CurrentAbilityId}-v2", StatBuffType.DamageOutput))
            .ToArray();

        Assert.True(playerClient.SubmitEvolution(playerTeamId, evolutionChoices).Succeeded);

        var settledSnapshot = host.GetSnapshot(host.HostParticipantId);
        Assert.DoesNotContain(playerTeamId, settledSnapshot.PendingEvolutionTeamIds);

        var winningBalance = settledSnapshot.SpectatorBalances.Single(balance => balance.SpectatorId == winningJoin.ParticipantId);
        var losingBalance = settledSnapshot.SpectatorBalances.Single(balance => balance.SpectatorId == losingJoin.ParticipantId);
        Assert.True(winningBalance.Balance > losingBalance.Balance);
    }

    [Fact]
    public void LiteNetLibTransport_WhenHostAndClientRunLocally_AllowsJoinAndSnapshotResync()
    {
        var listenPort = Random.Shared.Next(20000, 23000);

        using var hostTransport = new LiteNetLibMultiplayerSessionTransport(
            new LiteNetLibTransportOptions
            {
                Mode = LiteNetLibTransportMode.Host,
                ListenPort = listenPort,
                HostPort = listenPort,
                RequestTimeout = TimeSpan.FromSeconds(8)
            });

        var host = new MultiplayerHostSessionCoordinator(
            new UserProfile(Guid.NewGuid(), "LiteHost"),
            "4321",
            CreateSeededTeams(),
            new TournamentBracketService());

        hostTransport.RegisterHost(host);

        using var clientTransport = new LiteNetLibMultiplayerSessionTransport(
            new LiteNetLibTransportOptions
            {
                Mode = LiteNetLibTransportMode.Client,
                HostAddress = "127.0.0.1",
                HostPort = listenPort,
                RequestTimeout = TimeSpan.FromSeconds(8)
            });

        var client = new MultiplayerClientSessionService(clientTransport);

        var joinResponse = client.Join("LiteSpectator", host.JoinCode, SessionParticipantRole.Spectator);
        Assert.True(joinResponse.Accepted);

        var snapshot = client.RequestResync();
        Assert.Equal(host.SessionId, snapshot.SessionId);
        Assert.Contains(snapshot.Participants, participant => participant.Username == "LiteSpectator");
    }

    private static SessionCommandResult StartTournamentAsHost(
        InMemoryMultiplayerSessionTransport transport,
        MultiplayerHostSessionCoordinator host)
    {
        return transport.SendEnvelope(
            new SessionEnvelope(
                host.SessionId,
                host.JoinCode,
                host.HostParticipantId,
                1,
                DateTimeOffset.UtcNow,
                new StartTournamentCommandPayload()));
    }

    private static (InMemoryMultiplayerSessionTransport Transport, MultiplayerHostSessionCoordinator Host) CreateHostEnvironment(
        TimeProvider? timeProvider = null)
    {
        var transport = new InMemoryMultiplayerSessionTransport();
        var host = new MultiplayerHostSessionCoordinator(
            new UserProfile(Guid.NewGuid(), "HostUser"),
            "1234",
            CreateSeededTeams(),
            new TournamentBracketService(),
            timeProvider);

        transport.RegisterHost(host);
        return (transport, host);
    }

    private static IReadOnlyList<Team> CreateSeededTeams()
    {
        return Enumerable.Range(1, 8)
            .Select(
                seed => new Team(
                    Guid.NewGuid(),
                    $"Team {seed}",
                    new[]
                    {
                        new PlayerSlot(new UserProfile(Guid.NewGuid(), $"Team{seed}Melee"), RoleType.Melee, $"melee-{seed}"),
                        new PlayerSlot(new UserProfile(Guid.NewGuid(), $"Team{seed}Ranged"), RoleType.Ranged, $"ranged-{seed}")
                    }))
            .ToArray();
    }

    private static SessionCommandResult SubmitDefaultEvolution(MultiplayerHostSessionCoordinator host, Guid teamId)
    {
        var snapshot = host.GetSnapshot(host.HostParticipantId);
        var team = snapshot.Teams.Single(entry => entry.TeamId == teamId);
        var choices = team.Players
            .Select(
                player => new SessionEvolutionChoicePayload(
                    player.PlayerId,
                    $"{player.CurrentAbilityId}-upgrade",
                    player.Role == RoleType.Melee ? StatBuffType.Health : StatBuffType.DamageOutput))
            .ToArray();

        return host.SubmitEvolution(host.HostParticipantId, teamId, choices);
    }

    private sealed class MutableTimeProvider : TimeProvider
    {
        private DateTimeOffset utcNow;

        public MutableTimeProvider(DateTimeOffset initialUtcNow)
        {
            utcNow = initialUtcNow;
        }

        public override DateTimeOffset GetUtcNow()
        {
            return utcNow;
        }

        public void Advance(TimeSpan duration)
        {
            if (duration < TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(duration), "Duration must be non-negative.");
            }

            utcNow = utcNow.Add(duration);
        }
    }
}
