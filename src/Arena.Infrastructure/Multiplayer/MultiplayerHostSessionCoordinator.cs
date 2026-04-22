using System.Numerics;
using Arena.Combat;
using Arena.Core.Betting;
using Arena.Core.Evolution;
using Arena.Core.Players;
using Arena.Core.Tournaments;

namespace Arena.Infrastructure.Multiplayer;

/// <summary>
/// Owns the authoritative state for one host-created multiplayer session.
/// </summary>
public sealed class MultiplayerHostSessionCoordinator
{
    private const int SnapshotSchemaVersion = 2;
    private const int StartingSpectatorBalance = 1000;
    private static readonly TimeSpan CombatPumpInterval = TimeSpan.FromMilliseconds(5);
    private static readonly TimeSpan CombatSimulationStep = TimeSpan.FromMilliseconds(500);

    private readonly object gate = new();
    private readonly Dictionary<Guid, ParticipantState> participants = [];
    private readonly Dictionary<Guid, int> spectatorBalances = [];
    private readonly EvolutionPhaseService evolutionPhaseService;
    private readonly BetSettlementService betSettlementService;
    private readonly List<Bet> openBets = [];
    private readonly Dictionary<Guid, Vector2> latestCombatMovementByParticipant = [];
    private readonly HashSet<Guid> pendingEvolutionTeamIds = [];
    private readonly IReadOnlyList<Team> seededTeams;
    private readonly TimeProvider timeProvider;
    private readonly TournamentBracketService tournamentBracketService;

    private readonly HashSet<Guid> activeRoundTeamIds = [];

    private CombatMatchRequest? activeCombatRequest;
    private CombatMatchSimulator? activeCombatSimulator;
    private CombatMatchSnapshot? activeCombatSnapshot;
    private CancellationTokenSource? activeCombatPumpCancellationSource;
    private Task? activeCombatPumpTask;
    private TournamentBracket? bracket;
    private bool isClosed;
    private string? activeRoundMatchId;
    private long revision;
    private long serverEnvelopeSequence;
    private SessionStage stage;

    /// <summary>
    /// Creates a new host session coordinator.
    /// </summary>
    public MultiplayerHostSessionCoordinator(
        UserProfile host,
        string joinCode,
        IReadOnlyList<Team> seededTeams,
        TournamentBracketService tournamentBracketService,
        TimeProvider? timeProvider = null,
        EvolutionPhaseService? evolutionPhaseService = null,
        BetSettlementService? betSettlementService = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(seededTeams);
        this.tournamentBracketService = tournamentBracketService ?? throw new ArgumentNullException(nameof(tournamentBracketService));
        this.evolutionPhaseService = evolutionPhaseService ?? new EvolutionPhaseService();
        this.betSettlementService = betSettlementService ?? new BetSettlementService();

        if (seededTeams.Count != 8)
        {
            throw new ArgumentException("Host sessions require exactly eight seeded teams.", nameof(seededTeams));
        }

        SessionId = Guid.NewGuid();
        JoinCode = ValidateJoinCode(joinCode);
        HostParticipantId = host.Id;
        this.seededTeams = seededTeams;
        this.timeProvider = timeProvider ?? TimeProvider.System;

        var now = this.timeProvider.GetUtcNow();
        participants.Add(
            host.Id,
            new ParticipantState(
                host.Id,
                host.Username,
                SessionParticipantRole.Host,
                SessionParticipantRole.Host,
                true,
                now));

        stage = SessionStage.Lobby;
        revision = 1;
    }

    /// <summary>
    /// Raised whenever the authoritative session snapshot changes.
    /// </summary>
    public event EventHandler<HostSessionSnapshot>? SnapshotUpdated;

    /// <summary>
    /// Raised when the host session is closed.
    /// </summary>
    public event EventHandler<string>? SessionClosed;

    /// <summary>
    /// Gets the unique session id.
    /// </summary>
    public Guid SessionId { get; }

    /// <summary>
    /// Gets the four-digit join code.
    /// </summary>
    public string JoinCode { get; }

    /// <summary>
    /// Gets the participant id assigned to the host.
    /// </summary>
    public Guid HostParticipantId { get; }

    /// <summary>
    /// Assigns a connected player participant to one team slot.
    /// </summary>
    public SessionCommandResult AssignPlayerToTeam(Guid participantId, Guid teamId)
    {
        if (participantId == Guid.Empty)
        {
            throw new ArgumentException("Participant id must be a non-empty GUID.", nameof(participantId));
        }

        if (teamId == Guid.Empty)
        {
            throw new ArgumentException("Team id must be a non-empty GUID.", nameof(teamId));
        }

        HostSessionSnapshot? snapshotToPublish;
        SessionCommandResult result;

        lock (gate)
        {
            result = AssignPlayerToTeamLocked(participantId, teamId, out snapshotToPublish);
        }

        if (snapshotToPublish is not null)
        {
            SnapshotUpdated?.Invoke(this, snapshotToPublish);
        }

        return result;
    }

    /// <summary>
    /// Begins the active combat round for one ready bracket match.
    /// </summary>
    public SessionCommandResult BeginRound(string matchId)
    {
        if (string.IsNullOrWhiteSpace(matchId))
        {
            throw new ArgumentException("Match id is required.", nameof(matchId));
        }

        HostSessionSnapshot? snapshotToPublish = null;
        SessionCommandResult result;
        var shouldStartPump = false;

        lock (gate)
        {
            result = BeginRoundLocked(matchId.Trim(), out snapshotToPublish, out shouldStartPump);
        }

        if (shouldStartPump)
        {
            StartCombatPump();
        }

        if (snapshotToPublish is not null)
        {
            SnapshotUpdated?.Invoke(this, snapshotToPublish);
        }

        return result;
    }

    /// <summary>
    /// Completes the active combat round and advances the bracket.
    /// </summary>
    public SessionCommandResult CompleteRound(Guid winnerTeamId, DateTimeOffset? completedAt = null)
    {
        if (winnerTeamId == Guid.Empty)
        {
            throw new ArgumentException("Winner team id must be a non-empty GUID.", nameof(winnerTeamId));
        }

        HostSessionSnapshot? snapshotToPublish = null;
        SessionCommandResult result;

        lock (gate)
        {
            result = CompleteRoundLocked(winnerTeamId, completedAt, out snapshotToPublish, cancelCombatPump: true);
        }

        if (snapshotToPublish is not null)
        {
            SnapshotUpdated?.Invoke(this, snapshotToPublish);
        }

        return result;
    }

    /// <summary>
    /// Places one spectator bet in the authoritative session.
    /// </summary>
    public SessionCommandResult PlaceBet(Guid participantId, string matchId, Guid predictedWinnerTeamId, int amount)
    {
        if (participantId == Guid.Empty)
        {
            throw new ArgumentException("Participant id must be a non-empty GUID.", nameof(participantId));
        }

        HostSessionSnapshot? snapshotToPublish;
        SessionCommandResult result;

        lock (gate)
        {
            if (!participants.TryGetValue(participantId, out var participant))
            {
                return SessionCommandResult.Failed("The participant was not found in the host session.");
            }

            result = PlaceBetLocked(participant, matchId, predictedWinnerTeamId, amount, out snapshotToPublish);
        }

        if (snapshotToPublish is not null)
        {
            SnapshotUpdated?.Invoke(this, snapshotToPublish);
        }

        return result;
    }

    /// <summary>
    /// Applies one team's evolution submission in the authoritative session.
    /// </summary>
    public SessionCommandResult SubmitEvolution(Guid participantId, Guid teamId, IReadOnlyList<SessionEvolutionChoicePayload> choices)
    {
        if (participantId == Guid.Empty)
        {
            throw new ArgumentException("Participant id must be a non-empty GUID.", nameof(participantId));
        }

        if (teamId == Guid.Empty)
        {
            throw new ArgumentException("Team id must be a non-empty GUID.", nameof(teamId));
        }

        ArgumentNullException.ThrowIfNull(choices);

        HostSessionSnapshot? snapshotToPublish;
        SessionCommandResult result;

        lock (gate)
        {
            if (!participants.TryGetValue(participantId, out var participant))
            {
                return SessionCommandResult.Failed("The participant was not found in the host session.");
            }

            result = SubmitEvolutionLocked(participant, teamId, choices, out snapshotToPublish);
        }

        if (snapshotToPublish is not null)
        {
            SnapshotUpdated?.Invoke(this, snapshotToPublish);
        }

        return result;
    }

    /// <summary>
    /// Receives one participant's latest combat input.
    /// </summary>
    public SessionCommandResult ReceiveCombatInput(Guid participantId, Vector2 movement)
    {
        if (participantId == Guid.Empty)
        {
            throw new ArgumentException("Participant id must be a non-empty GUID.", nameof(participantId));
        }

        lock (gate)
        {
            if (!participants.TryGetValue(participantId, out var participant))
            {
                return SessionCommandResult.Failed("The participant was not found in the host session.");
            }

            return HandleCombatInputLocked(participant, movement);
        }
    }

    /// <summary>
    /// Creates a server-originated envelope for outbound events.
    /// </summary>
    public SessionEnvelope CreateServerEnvelope(SessionPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        lock (gate)
        {
            serverEnvelopeSequence++;
            return new SessionEnvelope(
                SessionId,
                JoinCode,
                HostParticipantId,
                serverEnvelopeSequence,
                timeProvider.GetUtcNow(),
                payload);
        }
    }

    /// <summary>
    /// Disconnects participants whose heartbeat has expired.
    /// </summary>
    public IReadOnlyList<Guid> DisconnectInactiveParticipants(TimeSpan timeout)
    {
        if (timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be greater than zero.");
        }

        var disconnectedParticipantIds = new List<Guid>();
        HostSessionSnapshot? snapshotToPublish = null;
        string? closeReason = null;

        lock (gate)
        {
            if (isClosed)
            {
                return disconnectedParticipantIds;
            }

            var now = timeProvider.GetUtcNow();
            var candidates = participants.Values
                .Where(
                    participant =>
                        participant.ParticipantId != HostParticipantId &&
                        participant.IsConnected &&
                        now - participant.LastHeartbeatAtUtc > timeout)
                .Select(participant => participant.ParticipantId)
                .ToArray();

            foreach (var participantId in candidates)
            {
                var commandResult = DisconnectParticipantLocked(
                    participantId,
                    "Heartbeat timeout.",
                    out var localSnapshot,
                    out var localCloseReason);

                if (commandResult.Succeeded)
                {
                    disconnectedParticipantIds.Add(participantId);
                }

                if (localSnapshot is not null)
                {
                    snapshotToPublish = localSnapshot;
                }

                if (localCloseReason is not null)
                {
                    closeReason = localCloseReason;
                }
            }
        }

        if (snapshotToPublish is not null)
        {
            SnapshotUpdated?.Invoke(this, snapshotToPublish);
        }

        if (closeReason is not null)
        {
            SessionClosed?.Invoke(this, closeReason);
        }

        return disconnectedParticipantIds;
    }

    /// <summary>
    /// Disconnects a participant from the session.
    /// </summary>
    public SessionCommandResult DisconnectParticipant(Guid participantId, string reason)
    {
        if (participantId == Guid.Empty)
        {
            throw new ArgumentException("Participant id must be a non-empty GUID.", nameof(participantId));
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Disconnect reason is required.", nameof(reason));
        }

        HostSessionSnapshot? snapshotToPublish;
        string? closeReason;

        SessionCommandResult result;
        lock (gate)
        {
            result = DisconnectParticipantLocked(participantId, reason.Trim(), out snapshotToPublish, out closeReason);
        }

        if (snapshotToPublish is not null)
        {
            SnapshotUpdated?.Invoke(this, snapshotToPublish);
        }

        if (closeReason is not null)
        {
            SessionClosed?.Invoke(this, closeReason);
        }

        return result;
    }

    /// <summary>
    /// Applies one inbound client command envelope on the host.
    /// </summary>
    public SessionCommandResult HandleEnvelope(SessionEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        HostSessionSnapshot? snapshotToPublish = null;
        string? closeReason = null;
        var shouldStartPump = false;

        SessionCommandResult result;
        lock (gate)
        {
            if (envelope.SessionId != SessionId)
            {
                return SessionCommandResult.Failed("The command session id does not match this host session.");
            }

            if (!string.Equals(envelope.LobbyCode, JoinCode, StringComparison.Ordinal))
            {
                return SessionCommandResult.Failed("The command join code does not match this host session.");
            }

            if (isClosed)
            {
                return SessionCommandResult.Failed("The host session is already closed.");
            }

            if (!participants.TryGetValue(envelope.ParticipantId, out var participant))
            {
                return SessionCommandResult.Failed("The command participant is not registered in this session.");
            }

            if (!participant.IsConnected)
            {
                return SessionCommandResult.Failed("The command participant is disconnected.");
            }

            if (envelope.SequenceNumber <= participant.LastInboundSequence)
            {
                return SessionCommandResult.Failed("Command sequence numbers must be strictly increasing per participant.");
            }

            participant.LastInboundSequence = envelope.SequenceNumber;

            result = envelope.Payload switch
            {
                StartTournamentCommandPayload => HandleStartTournamentLocked(participant, out snapshotToPublish),
                HeartbeatCommandPayload => HandleHeartbeatLocked(participant, envelope.SentAtUtc),
                DisconnectCommandPayload disconnect => DisconnectParticipantLocked(participant.ParticipantId, disconnect.Reason, out snapshotToPublish, out closeReason),
                AssignPlayerTeamCommandPayload assignTeam => AssignPlayerToTeamLocked(participant.ParticipantId, assignTeam.TeamId, out snapshotToPublish),
                PlaceBetCommandPayload placeBet => PlaceBetLocked(participant, placeBet.MatchId, placeBet.PredictedWinnerTeamId, placeBet.Amount, out snapshotToPublish),
                BeginRoundCommandPayload beginRound => BeginRoundLocked(beginRound.MatchId, out snapshotToPublish, out shouldStartPump),
                SubmitEvolutionCommandPayload submitEvolution => SubmitEvolutionLocked(participant, submitEvolution.TeamId, submitEvolution.Choices, out snapshotToPublish),
                CombatInputCommandPayload combatInput => HandleCombatInputLocked(participant, new Vector2(combatInput.MovementX, combatInput.MovementY)),
                _ => SessionCommandResult.Failed($"Payload '{envelope.Payload.PayloadType}' is not supported by the host.")
            };
        }

        if (shouldStartPump)
        {
            StartCombatPump();
        }

        if (snapshotToPublish is not null)
        {
            SnapshotUpdated?.Invoke(this, snapshotToPublish);
        }

        if (closeReason is not null)
        {
            SessionClosed?.Invoke(this, closeReason);
        }

        return result;
    }

    /// <summary>
    /// Gets a full session snapshot for a known participant.
    /// </summary>
    public HostSessionSnapshot GetSnapshot(Guid participantId)
    {
        if (participantId == Guid.Empty)
        {
            throw new ArgumentException("Participant id must be a non-empty GUID.", nameof(participantId));
        }

        lock (gate)
        {
            if (!participants.ContainsKey(participantId))
            {
                throw new InvalidOperationException("The participant is not registered in this host session.");
            }

            return CreateSnapshotLocked();
        }
    }

    /// <summary>
    /// Gets all participant ids currently tracked by this host session.
    /// </summary>
    public IReadOnlyList<Guid> GetKnownParticipantIds()
    {
        lock (gate)
        {
            return participants.Keys.ToArray();
        }
    }

    /// <summary>
    /// Attempts to join or reconnect a participant.
    /// </summary>
    public SessionJoinResponse JoinParticipant(SessionJoinRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        HostSessionSnapshot? snapshotToPublish = null;
        SessionJoinResponse response;

        lock (gate)
        {
            if (isClosed)
            {
                return SessionJoinResponse.Rejected("The session is already closed.");
            }

            if (!string.Equals(JoinCode, request.JoinCode, StringComparison.Ordinal))
            {
                return SessionJoinResponse.Rejected("The entered join code is invalid.");
            }

            if (request.RequestedRole == SessionParticipantRole.Host)
            {
                return SessionJoinResponse.Rejected("Only the existing host can use the host role.");
            }

            if (request.ReconnectParticipantId.HasValue)
            {
                var reconnectId = request.ReconnectParticipantId.Value;
                if (reconnectId == Guid.Empty)
                {
                    return SessionJoinResponse.Rejected("Reconnect participant id must be a non-empty GUID.");
                }

                if (!participants.TryGetValue(reconnectId, out var existingParticipant))
                {
                    return SessionJoinResponse.Rejected("Reconnect failed because the participant id was not found.");
                }

                if (existingParticipant.IsConnected)
                {
                    return SessionJoinResponse.Rejected("Reconnect failed because the participant is already connected.");
                }

                if (!string.Equals(existingParticipant.Username, request.Username, StringComparison.Ordinal))
                {
                    return SessionJoinResponse.Rejected("Reconnect failed because the username does not match.");
                }

                existingParticipant.IsConnected = true;
                existingParticipant.LastHeartbeatAtUtc = timeProvider.GetUtcNow();

                if (existingParticipant.PreferredRole == SessionParticipantRole.Player &&
                    existingParticipant.AssignedTeamId.HasValue &&
                    IsTeamInActiveRoundLocked(existingParticipant.AssignedTeamId.Value) &&
                    IsTeamStillAliveLocked(existingParticipant.AssignedTeamId.Value))
                {
                    existingParticipant.IsRoundPlaySuspended = true;
                }

                RefreshParticipantRoleLocked(existingParticipant);

                revision++;
                snapshotToPublish = CreateSnapshotLocked();
                response = SessionJoinResponse.Success(existingParticipant.ParticipantId, snapshotToPublish, true);
            }
            else
            {
                if (participants.Values.Any(
                        participant =>
                            participant.IsConnected &&
                            string.Equals(participant.Username, request.Username, StringComparison.OrdinalIgnoreCase)))
                {
                    return SessionJoinResponse.Rejected("The selected username is already in use for this session.");
                }

                var participantId = Guid.NewGuid();
                var effectiveRole = request.RequestedRole == SessionParticipantRole.Player
                    ? SessionParticipantRole.Player
                    : SessionParticipantRole.Spectator;

                participants.Add(
                    participantId,
                    new ParticipantState(
                        participantId,
                        request.Username,
                        effectiveRole,
                        request.RequestedRole,
                        true,
                        timeProvider.GetUtcNow()));

                if (request.RequestedRole == SessionParticipantRole.Spectator)
                {
                    spectatorBalances[participantId] = StartingSpectatorBalance;
                }

                revision++;
                snapshotToPublish = CreateSnapshotLocked();
                response = SessionJoinResponse.Success(participantId, snapshotToPublish, false);
            }
        }

        SnapshotUpdated?.Invoke(this, snapshotToPublish!);
        return response;
    }

    /// <summary>
    /// Closes the host session for all participants.
    /// </summary>
    public SessionCommandResult Shutdown(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Shutdown reason is required.", nameof(reason));
        }

        var trimmedReason = reason.Trim();

        lock (gate)
        {
            if (isClosed)
            {
                return SessionCommandResult.Failed("The host session is already closed.");
            }

            isClosed = true;
            stage = SessionStage.Closed;
            revision++;

            foreach (var participant in participants.Values)
            {
                participant.IsConnected = false;
            }

            CancelActiveCombatPumpLocked();
            activeCombatRequest = null;
            activeCombatSimulator = null;
            activeCombatSnapshot = null;
            activeRoundMatchId = null;
            activeRoundTeamIds.Clear();
            latestCombatMovementByParticipant.Clear();
        }

        SessionClosed?.Invoke(this, trimmedReason);
        return SessionCommandResult.Success("Host session closed.");
    }

    private static string ValidateJoinCode(string joinCode)
    {
        if (string.IsNullOrWhiteSpace(joinCode))
        {
            throw new ArgumentException("Join code is required.", nameof(joinCode));
        }

        var trimmedCode = joinCode.Trim();
        if (trimmedCode.Length != 4 || !trimmedCode.All(char.IsDigit))
        {
            throw new ArgumentException("Join code must be a four-digit value.", nameof(joinCode));
        }

        return trimmedCode;
    }

    private SessionCommandResult AssignPlayerToTeamLocked(Guid participantId, Guid teamId, out HostSessionSnapshot? snapshotToPublish)
    {
        snapshotToPublish = null;

        if (isClosed)
        {
            return SessionCommandResult.Failed("The host session is already closed.");
        }

        if (!participants.TryGetValue(participantId, out var participant))
        {
            return SessionCommandResult.Failed("The selected participant was not found.");
        }

        if (participant.PreferredRole != SessionParticipantRole.Player)
        {
            return SessionCommandResult.Failed("Only player participants can be assigned to a team.");
        }

        if (!seededTeams.Any(team => team.Id == teamId))
        {
            return SessionCommandResult.Failed("The selected team was not found in the seeded tournament teams.");
        }

        if (bracket is not null && !IsTeamStillAliveLocked(teamId))
        {
            return SessionCommandResult.Failed("The selected team is no longer active in the bracket.");
        }

        if (IsTeamInActiveRoundLocked(teamId))
        {
            return SessionCommandResult.Failed("The selected team is already in an active combat round.");
        }

        var team = seededTeams.Single(entry => entry.Id == teamId);
        var occupiedRoles = participants.Values
            .Where(candidate =>
                candidate.ParticipantId != participantId &&
                candidate.PreferredRole == SessionParticipantRole.Player &&
                candidate.AssignedTeamId == teamId &&
                candidate.AssignedTeamRole.HasValue)
            .Select(candidate => candidate.AssignedTeamRole!.Value)
            .ToHashSet();

        var assignedRole = team.Players
            .OrderBy(player => player.Role)
            .Select(player => player.Role)
            .FirstOrDefault(role => !occupiedRoles.Contains(role));

        if (occupiedRoles.Count >= team.Players.Count || occupiedRoles.Contains(assignedRole) && team.Players.Count > 0)
        {
            return SessionCommandResult.Failed("The selected team already has two assigned players.");
        }

        participant.AssignedTeamId = teamId;
        participant.AssignedTeamRole = assignedRole;
        participant.IsRoundPlaySuspended = false;
        RefreshParticipantRoleLocked(participant);

        revision++;
        snapshotToPublish = CreateSnapshotLocked();
        return SessionCommandResult.Success("Player assigned to team.");
    }

    private SessionCommandResult BeginRoundLocked(string matchId, out HostSessionSnapshot? snapshotToPublish, out bool shouldStartPump)
    {
        snapshotToPublish = null;
        shouldStartPump = false;

        if (isClosed)
        {
            return SessionCommandResult.Failed("The host session is already closed.");
        }

        if (stage != SessionStage.TournamentInProgress || bracket is null)
        {
            return SessionCommandResult.Failed("The tournament must be started before beginning a combat round.");
        }

        if (pendingEvolutionTeamIds.Count > 0)
        {
            return SessionCommandResult.Failed("Resolve the pending evolution phase before starting the next combat round.");
        }

        if (!string.IsNullOrEmpty(activeRoundMatchId))
        {
            return SessionCommandResult.Failed("A combat round is already active.");
        }

        var match = bracket.GetMatch(matchId);
        if (match.State != BracketMatchState.Ready || !match.TeamAId.HasValue || !match.TeamBId.HasValue)
        {
            return SessionCommandResult.Failed("The selected match is not ready to start a combat round.");
        }

        activeRoundMatchId = match.Id;
        activeRoundTeamIds.Clear();
        activeRoundTeamIds.Add(match.TeamAId.Value);
        activeRoundTeamIds.Add(match.TeamBId.Value);
        latestCombatMovementByParticipant.Clear();

        activeCombatRequest = CreateCombatMatchRequestLocked(match);
        activeCombatSimulator = new CombatMatchSimulator(activeCombatRequest);
        activeCombatSnapshot = activeCombatSimulator.Snapshot;

        RefreshAllParticipantRolesLocked();
        revision++;
        snapshotToPublish = CreateSnapshotLocked();
        shouldStartPump = true;
        return SessionCommandResult.Success($"Active combat round started for match '{match.Id}'.");
    }

    private SessionCommandResult CompleteRoundLocked(
        Guid winnerTeamId,
        DateTimeOffset? completedAt,
        out HostSessionSnapshot? snapshotToPublish,
        bool cancelCombatPump)
    {
        snapshotToPublish = null;

        if (isClosed)
        {
            return SessionCommandResult.Failed("The host session is already closed.");
        }

        if (stage != SessionStage.TournamentInProgress || bracket is null)
        {
            return SessionCommandResult.Failed("The tournament must be started before completing a combat round.");
        }

        if (string.IsNullOrWhiteSpace(activeRoundMatchId))
        {
            return SessionCommandResult.Failed("No combat round is currently active.");
        }

        BracketMatch match;
        try
        {
            match = bracket.GetMatch(activeRoundMatchId);
        }
        catch (Exception exception)
        {
            return SessionCommandResult.Failed(exception.Message);
        }

        if (!match.TeamAId.HasValue || !match.TeamBId.HasValue)
        {
            return SessionCommandResult.Failed("The active match is missing one or more teams.");
        }

        RoundResult roundResult;
        try
        {
            roundResult = tournamentBracketService.RecordMatchResult(bracket, activeRoundMatchId, winnerTeamId, completedAt);
        }
        catch (Exception exception)
        {
            return SessionCommandResult.Failed(exception.Message);
        }

        SettleBetsForMatchLocked(roundResult.MatchId, roundResult.WinnerTeamId);

        if (!bracket.IsCompleted)
        {
            pendingEvolutionTeamIds.Clear();
            pendingEvolutionTeamIds.Add(match.TeamAId.Value);
            pendingEvolutionTeamIds.Add(match.TeamBId.Value);
        }
        else
        {
            pendingEvolutionTeamIds.Clear();
        }

        if (cancelCombatPump)
        {
            CancelActiveCombatPumpLocked();
        }

        activeCombatRequest = null;
        activeCombatSimulator = null;
        activeCombatSnapshot = null;
        activeRoundMatchId = null;
        activeRoundTeamIds.Clear();
        latestCombatMovementByParticipant.Clear();

        RefreshAllParticipantRolesLocked();
        revision++;
        snapshotToPublish = CreateSnapshotLocked();
        return SessionCommandResult.Success($"Round '{roundResult.MatchId}' completed.");
    }

    private SessionCommandResult PlaceBetLocked(
        ParticipantState participant,
        string matchId,
        Guid predictedWinnerTeamId,
        int amount,
        out HostSessionSnapshot? snapshotToPublish)
    {
        snapshotToPublish = null;

        if (isClosed)
        {
            return SessionCommandResult.Failed("The host session is already closed.");
        }

        if (stage != SessionStage.TournamentInProgress || bracket is null)
        {
            return SessionCommandResult.Failed("The tournament must be started before placing bets.");
        }

        if (!participant.IsConnected)
        {
            return SessionCommandResult.Failed("Disconnected participants cannot place bets.");
        }

        if (!spectatorBalances.TryGetValue(participant.ParticipantId, out var balance))
        {
            return SessionCommandResult.Failed("Only spectator participants can place bets.");
        }

        if (string.IsNullOrWhiteSpace(matchId))
        {
            return SessionCommandResult.Failed("Match id is required.");
        }

        if (predictedWinnerTeamId == Guid.Empty)
        {
            return SessionCommandResult.Failed("Predicted winner id must be a non-empty GUID.");
        }

        if (amount <= 0)
        {
            return SessionCommandResult.Failed("Bet amount must be greater than zero.");
        }

        var trimmedMatchId = matchId.Trim();
        BracketMatch match;
        try
        {
            match = bracket.GetMatch(trimmedMatchId);
        }
        catch (Exception exception)
        {
            return SessionCommandResult.Failed(exception.Message);
        }

        if (match.State != BracketMatchState.Ready || !match.TeamAId.HasValue || !match.TeamBId.HasValue)
        {
            return SessionCommandResult.Failed("Bets can only be placed on ready matches before combat starts.");
        }

        if (predictedWinnerTeamId != match.TeamAId.Value && predictedWinnerTeamId != match.TeamBId.Value)
        {
            return SessionCommandResult.Failed("The selected winner does not belong to the selected match.");
        }

        if (amount > balance)
        {
            return SessionCommandResult.Failed("A spectator cannot bet more than the current tournament balance.");
        }

        if (openBets.Any(bet => bet.SpectatorId == participant.ParticipantId && string.Equals(bet.MatchId, trimmedMatchId, StringComparison.Ordinal)))
        {
            return SessionCommandResult.Failed("Each spectator can only place one active bet per round.");
        }

        openBets.Add(new Bet(Guid.NewGuid(), participant.ParticipantId, trimmedMatchId, predictedWinnerTeamId, amount));
        revision++;
        snapshotToPublish = CreateSnapshotLocked();
        return SessionCommandResult.Success("Bet placed.");
    }

    private SessionCommandResult SubmitEvolutionLocked(
        ParticipantState participant,
        Guid teamId,
        IReadOnlyList<SessionEvolutionChoicePayload> choices,
        out HostSessionSnapshot? snapshotToPublish)
    {
        snapshotToPublish = null;

        if (isClosed)
        {
            return SessionCommandResult.Failed("The host session is already closed.");
        }

        if (bracket is null)
        {
            return SessionCommandResult.Failed("The tournament must be started before applying evolution choices.");
        }

        if (!pendingEvolutionTeamIds.Contains(teamId))
        {
            return SessionCommandResult.Failed("The selected team is not waiting on an evolution submission.");
        }

        if (!IsParticipantAuthorizedForTeamLocked(participant, teamId))
        {
            return SessionCommandResult.Failed("Only the host or a player assigned to that team can submit the evolution phase.");
        }

        try
        {
            evolutionPhaseService.ApplyChoices(
                bracket.Teams[teamId],
                choices.Select(choice => new EvolutionChoice(choice.PlayerId, choice.ReplacementAbilityId, choice.BuffType)));
        }
        catch (Exception exception)
        {
            return SessionCommandResult.Failed(exception.Message);
        }

        pendingEvolutionTeamIds.Remove(teamId);
        revision++;
        snapshotToPublish = CreateSnapshotLocked();
        return SessionCommandResult.Success("Evolution choices applied.");
    }

    private HostSessionSnapshot CreateSnapshotLocked()
    {
        var participantSnapshots = participants.Values
            .OrderBy(participant => participant.Role)
            .ThenBy(participant => participant.Username, StringComparer.Ordinal)
            .Select(
                participant => new SessionParticipantSnapshot(
                    participant.ParticipantId,
                    participant.Username,
                    participant.Role,
                    participant.PreferredRole,
                    participant.AssignedTeamId,
                    participant.AssignedTeamRole,
                    participant.IsConnected,
                    participant.IsRoundPlaySuspended,
                    participant.LastHeartbeatAtUtc))
            .ToArray();

        var teamSnapshots = seededTeams
            .OrderBy(team => team.Name, StringComparer.Ordinal)
            .Select(
                team => new SessionTeamSnapshot(
                    team.Id,
                    team.Name,
                    team.Players
                        .OrderBy(player => player.Role)
                        .Select(
                            player => new SessionTeamPlayerSnapshot(
                                player.PlayerId,
                                player.Profile.Username,
                                player.Role,
                                player.CurrentAbilityId,
                                player.Buffs.ToArray()))
                        .ToArray()))
            .ToArray();

        SessionBracketSnapshot? bracketSnapshot = null;
        if (bracket is not null)
        {
            var matchSnapshots = bracket.Matches.Values
                .OrderBy(match => match.Sequence)
                .Select(
                    match => new SessionMatchSnapshot(
                        match.Id,
                        match.Side,
                        match.Round,
                        match.Sequence,
                        match.TeamAId,
                        match.TeamBId,
                        match.State,
                        match.Result?.WinnerTeamId,
                        match.Result?.LoserTeamId,
                        match.Result?.CompletedAt))
                .ToArray();

            bracketSnapshot = new SessionBracketSnapshot(
                bracket.Id,
                bracket.IsCompleted,
                bracket.ChampionTeamId,
                bracket.RunnerUpTeamId,
                bracket.ThirdPlaceTeamId,
                matchSnapshots,
                bracket.ReadyMatches.Select(match => match.Id).ToArray());
        }

        var spectatorBalanceSnapshots = spectatorBalances
            .OrderByDescending(entry => entry.Value)
            .ThenBy(entry => participants[entry.Key].Username, StringComparer.Ordinal)
            .Select(
                entry => new SessionSpectatorBalanceSnapshot(
                    entry.Key,
                    participants[entry.Key].Username,
                    entry.Value))
            .ToArray();

        var openBetSnapshots = openBets
            .OrderByDescending(bet => bet.Amount)
            .ThenBy(bet => participants[bet.SpectatorId].Username, StringComparer.Ordinal)
            .Select(
                bet => new SessionOpenBetSnapshot(
                    bet.Id,
                    bet.SpectatorId,
                    participants[bet.SpectatorId].Username,
                    bet.MatchId,
                    bet.PredictedWinnerTeamId,
                    bet.Amount))
            .ToArray();

        return new HostSessionSnapshot(
            SnapshotSchemaVersion,
            SessionId,
            JoinCode,
            revision,
            stage,
            timeProvider.GetUtcNow(),
            activeRoundMatchId,
            activeRoundTeamIds.OrderBy(id => id).ToArray(),
            participantSnapshots,
            teamSnapshots,
            bracketSnapshot,
                spectatorBalanceSnapshots,
                openBetSnapshots,
                pendingEvolutionTeamIds.OrderBy(id => id).ToArray(),
                activeCombatSnapshot);
    }

    private SessionCommandResult DisconnectParticipantLocked(
        Guid participantId,
        string reason,
        out HostSessionSnapshot? snapshotToPublish,
        out string? closeReason)
    {
        snapshotToPublish = null;
        closeReason = null;

        if (isClosed)
        {
            return SessionCommandResult.Failed("The host session is already closed.");
        }

        if (!participants.TryGetValue(participantId, out var participant))
        {
            return SessionCommandResult.Failed("The participant was not found in the host session.");
        }

        if (!participant.IsConnected)
        {
            return SessionCommandResult.Failed("The participant is already disconnected.");
        }

        if (participantId == HostParticipantId)
        {
            isClosed = true;
            stage = SessionStage.Closed;

            foreach (var trackedParticipant in participants.Values)
            {
                trackedParticipant.IsConnected = false;
            }

            revision++;
            closeReason = reason;
            return SessionCommandResult.Success("Host disconnected and closed the session.");
        }

        participant.IsConnected = false;
        participant.LastHeartbeatAtUtc = timeProvider.GetUtcNow();
        latestCombatMovementByParticipant.Remove(participantId);

        var shouldRemoveParticipant = stage == SessionStage.Lobby && participant.PreferredRole == SessionParticipantRole.Spectator;
        if (shouldRemoveParticipant)
        {
            participants.Remove(participantId);
            spectatorBalances.Remove(participantId);
            openBets.RemoveAll(bet => bet.SpectatorId == participantId);
        }

        revision++;
        snapshotToPublish = CreateSnapshotLocked();
        return SessionCommandResult.Success("Participant disconnected.");
    }

    private SessionCommandResult HandleHeartbeatLocked(ParticipantState participant, DateTimeOffset heartbeatTimestamp)
    {
        if (heartbeatTimestamp > participant.LastHeartbeatAtUtc)
        {
            participant.LastHeartbeatAtUtc = heartbeatTimestamp;
        }

        return SessionCommandResult.Success("Heartbeat acknowledged.");
    }

    private SessionCommandResult HandleStartTournamentLocked(ParticipantState participant, out HostSessionSnapshot? snapshotToPublish)
    {
        snapshotToPublish = null;

        if (participant.Role != SessionParticipantRole.Host)
        {
            return SessionCommandResult.Failed("Only the host can start the tournament.");
        }

        if (stage != SessionStage.Lobby)
        {
            return SessionCommandResult.Failed("The tournament can only start while the session is in lobby stage.");
        }

        bracket = tournamentBracketService.CreateBracket(seededTeams);
        stage = SessionStage.TournamentInProgress;
        pendingEvolutionTeamIds.Clear();
        openBets.Clear();
        RefreshAllParticipantRolesLocked();
        revision++;

        snapshotToPublish = CreateSnapshotLocked();
        return SessionCommandResult.Success("Tournament started by host.");
    }

    private SessionCommandResult HandleCombatInputLocked(ParticipantState participant, Vector2 movement)
    {
        if (isClosed)
        {
            return SessionCommandResult.Failed("The host session is already closed.");
        }

        if (activeCombatSimulator is null || activeCombatRequest is null || string.IsNullOrWhiteSpace(activeRoundMatchId))
        {
            return SessionCommandResult.Failed("No combat round is currently active.");
        }

        if (!participant.IsConnected)
        {
            return SessionCommandResult.Failed("Disconnected participants cannot send combat input.");
        }

        if (participant.PreferredRole != SessionParticipantRole.Player ||
            !participant.AssignedTeamId.HasValue ||
            !participant.AssignedTeamRole.HasValue)
        {
            return SessionCommandResult.Failed("Only assigned players can send combat input.");
        }

        if (!activeRoundTeamIds.Contains(participant.AssignedTeamId.Value))
        {
            return SessionCommandResult.Failed("The assigned team is not part of the active combat round.");
        }

        latestCombatMovementByParticipant[participant.ParticipantId] = movement;
        return SessionCommandResult.Success("Combat input received.");
    }

    private bool IsTeamInActiveRoundLocked(Guid teamId)
    {
        return activeRoundTeamIds.Contains(teamId);
    }

    private bool IsTeamStillAliveLocked(Guid teamId)
    {
        if (bracket is null)
        {
            return true;
        }

        if (!bracket.TeamStates.TryGetValue(teamId, out var teamState))
        {
            return false;
        }

        return teamState.IsActive;
    }

    private bool IsParticipantAuthorizedForTeamLocked(ParticipantState participant, Guid teamId)
    {
        if (participant.Role == SessionParticipantRole.Host)
        {
            return true;
        }

        return participant.PreferredRole == SessionParticipantRole.Player && participant.AssignedTeamId == teamId;
    }

    private CombatMatchRequest CreateCombatMatchRequestLocked(BracketMatch match)
    {
        ArgumentNullException.ThrowIfNull(bracket);

        var teamA = bracket.Teams[match.TeamAId!.Value];
        var teamB = bracket.Teams[match.TeamBId!.Value];

        var teamAControlAssignments = GetTeamControlAssignmentsLocked(teamA.Id);
        var teamBControlAssignments = GetTeamControlAssignmentsLocked(teamB.Id);

        return new CombatMatchRequest(
            match.Id,
            CreateCombatTeamDefinition(teamA),
            CreateCombatTeamDefinition(teamB),
            TimeSpan.FromSeconds(60),
            new CombatControlAssignments(
                teamAControlAssignments.Contains(RoleType.Melee),
                teamAControlAssignments.Contains(RoleType.Ranged),
                teamBControlAssignments.Contains(RoleType.Melee),
                teamBControlAssignments.Contains(RoleType.Ranged)));
    }

    private HashSet<RoleType> GetTeamControlAssignmentsLocked(Guid teamId)
    {
        return participants.Values
            .Where(participant =>
                participant.IsConnected &&
                !participant.IsRoundPlaySuspended &&
                participant.PreferredRole == SessionParticipantRole.Player &&
                participant.AssignedTeamId == teamId &&
                participant.AssignedTeamRole.HasValue)
            .Select(participant => participant.AssignedTeamRole!.Value)
            .ToHashSet();
    }

    private CombatInputFrame BuildCombatInputFrameLocked()
    {
        if (activeCombatRequest is null || activeRoundTeamIds.Count != 2)
        {
            return CombatInputFrame.None;
        }

        var orderedTeamIds = activeRoundTeamIds.OrderBy(id => id).ToArray();
        var teamAId = activeCombatRequest.TeamA.TeamId;
        var teamBId = activeCombatRequest.TeamB.TeamId;

        Vector2 teamAMeleeMovement = Vector2.Zero;
        Vector2 teamARangedMovement = Vector2.Zero;
        Vector2 teamBMeleeMovement = Vector2.Zero;
        Vector2 teamBRangedMovement = Vector2.Zero;

        foreach (var participant in participants.Values)
        {
            if (!participant.IsConnected ||
                participant.IsRoundPlaySuspended ||
                participant.AssignedTeamId is null ||
                participant.AssignedTeamRole is null ||
                !latestCombatMovementByParticipant.TryGetValue(participant.ParticipantId, out var movement))
            {
                continue;
            }

            if (participant.AssignedTeamId == teamAId)
            {
                if (participant.AssignedTeamRole == RoleType.Melee)
                {
                    teamAMeleeMovement = movement;
                }
                else
                {
                    teamARangedMovement = movement;
                }
            }
            else if (participant.AssignedTeamId == teamBId)
            {
                if (participant.AssignedTeamRole == RoleType.Melee)
                {
                    teamBMeleeMovement = movement;
                }
                else
                {
                    teamBRangedMovement = movement;
                }
            }
        }

        return new CombatInputFrame(teamAMeleeMovement, teamARangedMovement, teamBMeleeMovement, teamBRangedMovement);
    }

    private static CombatTeamDefinition CreateCombatTeamDefinition(Team team)
    {
        return new CombatTeamDefinition(
            team.Id,
            team.Name,
            team.Players
                .OrderBy(player => player.Role)
                .Select(CreateCombatFighterDefinition)
                .ToArray());
    }

    private static CombatFighterDefinition CreateCombatFighterDefinition(PlayerSlot player)
    {
        return new CombatFighterDefinition(
            player.PlayerId,
            player.Profile.Username,
            player.Role,
            player.CurrentAbilityId,
            player.Buffs);
    }

    private void SettleBetsForMatchLocked(string matchId, Guid winnerTeamId)
    {
        var matchBets = openBets.Where(bet => string.Equals(bet.MatchId, matchId, StringComparison.Ordinal)).ToArray();
        if (matchBets.Length == 0)
        {
            return;
        }

        var settlements = betSettlementService.SettleBets(matchBets, winnerTeamId);
        foreach (var settlement in settlements)
        {
            spectatorBalances[settlement.SpectatorId] += settlement.NetChange;
        }

        openBets.RemoveAll(bet => string.Equals(bet.MatchId, matchId, StringComparison.Ordinal));
    }

    private void StartCombatPump()
    {
        lock (gate)
        {
            if (activeCombatSimulator is null || activeCombatPumpTask is not null)
            {
                return;
            }

            activeCombatPumpCancellationSource = new CancellationTokenSource();
            activeCombatPumpTask = Task.Run(() => PumpCombatRoundAsync(activeCombatPumpCancellationSource.Token));
        }
    }

    private async Task PumpCombatRoundAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(CombatPumpInterval, cancellationToken).ConfigureAwait(false);

                HostSessionSnapshot? snapshotToPublish;
                var roundCompleted = false;

                lock (gate)
                {
                    if (cancellationToken.IsCancellationRequested || isClosed || activeCombatSimulator is null)
                    {
                        activeCombatPumpTask = null;
                        activeCombatPumpCancellationSource = null;
                        return;
                    }

                    activeCombatSimulator.Step(CombatSimulationStep, BuildCombatInputFrameLocked());
                    activeCombatSnapshot = activeCombatSimulator.Snapshot;

                    if (activeCombatSimulator.Result is not null)
                    {
                        _ = CompleteRoundLocked(activeCombatSimulator.Result.WinnerTeamId, timeProvider.GetUtcNow(), out snapshotToPublish, cancelCombatPump: false);
                        activeCombatPumpTask = null;
                        activeCombatPumpCancellationSource = null;
                        roundCompleted = true;
                    }
                    else
                    {
                        revision++;
                        snapshotToPublish = CreateSnapshotLocked();
                    }
                }

                SnapshotUpdated?.Invoke(this, snapshotToPublish!);

                if (roundCompleted)
                {
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            lock (gate)
            {
                activeCombatPumpTask = null;
                activeCombatPumpCancellationSource = null;
            }
        }
    }

    private void CancelActiveCombatPumpLocked()
    {
        activeCombatPumpCancellationSource?.Cancel();
        activeCombatPumpCancellationSource = null;
        activeCombatPumpTask = null;
    }

    private void RefreshAllParticipantRolesLocked()
    {
        foreach (var participant in participants.Values)
        {
            RefreshParticipantRoleLocked(participant);
        }
    }

    private void RefreshParticipantRoleLocked(ParticipantState participant)
    {
        if (participant.PreferredRole == SessionParticipantRole.Host)
        {
            participant.Role = SessionParticipantRole.Host;
            participant.IsRoundPlaySuspended = false;
            return;
        }

        if (participant.PreferredRole != SessionParticipantRole.Player)
        {
            participant.Role = SessionParticipantRole.Spectator;
            participant.IsRoundPlaySuspended = false;
            return;
        }

        if (!participant.AssignedTeamId.HasValue)
        {
            participant.Role = stage == SessionStage.Lobby
                ? SessionParticipantRole.Player
                : SessionParticipantRole.Spectator;
            participant.IsRoundPlaySuspended = false;
            return;
        }

        if (!IsTeamStillAliveLocked(participant.AssignedTeamId.Value))
        {
            participant.Role = SessionParticipantRole.Spectator;
            participant.IsRoundPlaySuspended = false;
            return;
        }

        if (stage != SessionStage.TournamentInProgress)
        {
            participant.Role = SessionParticipantRole.Player;
            participant.IsRoundPlaySuspended = false;
            return;
        }

        if (IsTeamInActiveRoundLocked(participant.AssignedTeamId.Value))
        {
            participant.Role = participant.IsRoundPlaySuspended
                ? SessionParticipantRole.Spectator
                : SessionParticipantRole.Player;
            return;
        }

        participant.IsRoundPlaySuspended = false;
        participant.Role = SessionParticipantRole.Player;
    }

    private sealed class ParticipantState
    {
        public ParticipantState(
            Guid participantId,
            string username,
            SessionParticipantRole role,
            SessionParticipantRole preferredRole,
            bool isConnected,
            DateTimeOffset lastHeartbeatAtUtc)
        {
            if (participantId == Guid.Empty)
            {
                throw new ArgumentException("Participant id must be a non-empty GUID.", nameof(participantId));
            }

            if (string.IsNullOrWhiteSpace(username))
            {
                throw new ArgumentException("Username is required.", nameof(username));
            }

            ParticipantId = participantId;
            Username = username;
            Role = role;
            PreferredRole = preferredRole;
            IsConnected = isConnected;
            LastHeartbeatAtUtc = lastHeartbeatAtUtc;
        }

        public Guid? AssignedTeamId { get; set; }

        public RoleType? AssignedTeamRole { get; set; }

        public bool IsConnected { get; set; }

        public bool IsRoundPlaySuspended { get; set; }

        public DateTimeOffset LastHeartbeatAtUtc { get; set; }

        public long LastInboundSequence { get; set; }

        public Guid ParticipantId { get; }

        public SessionParticipantRole PreferredRole { get; }

        public SessionParticipantRole Role { get; set; }

        public string Username { get; }
    }
}
