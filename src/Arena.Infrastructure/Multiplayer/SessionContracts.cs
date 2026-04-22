using Arena.Combat;
using Arena.Core.Players;
using Arena.Core.Tournaments;

namespace Arena.Infrastructure.Multiplayer;

/// <summary>
/// Represents the coarse lifecycle stage of one multiplayer session.
/// </summary>
public enum SessionStage
{
    Lobby = 0,
    TournamentInProgress = 1,
    Closed = 2
}

/// <summary>
/// Enumerates payload categories exchanged through session envelopes.
/// </summary>
public enum SessionPayloadType
{
    StartTournamentCommand = 0,
    HeartbeatCommand = 1,
    DisconnectCommand = 2,
    SnapshotEvent = 3,
    SessionClosedEvent = 4,
    AssignPlayerTeamCommand = 5,
    PlaceBetCommand = 6,
    BeginRoundCommand = 7,
    SubmitEvolutionCommand = 8,
    CombatInputCommand = 9
}

/// <summary>
/// Base type for all session payloads.
/// </summary>
public abstract record SessionPayload
{
    /// <summary>
    /// Creates a new payload base.
    /// </summary>
    protected SessionPayload(SessionPayloadType payloadType)
    {
        PayloadType = payloadType;
    }

    /// <summary>
    /// Gets the payload discriminator used for transport routing.
    /// </summary>
    public SessionPayloadType PayloadType { get; }
}

/// <summary>
/// Command payload requesting that the host starts the bracket.
/// </summary>
public sealed record StartTournamentCommandPayload : SessionPayload
{
    /// <summary>
    /// Creates a new start-tournament command payload.
    /// </summary>
    public StartTournamentCommandPayload()
        : base(SessionPayloadType.StartTournamentCommand)
    {
    }
}

/// <summary>
/// Command payload used by clients to keep their connection alive.
/// </summary>
public sealed record HeartbeatCommandPayload : SessionPayload
{
    /// <summary>
    /// Creates a new heartbeat command payload.
    /// </summary>
    public HeartbeatCommandPayload()
        : base(SessionPayloadType.HeartbeatCommand)
    {
    }
}

/// <summary>
/// Command payload requesting participant disconnect.
/// </summary>
public sealed record DisconnectCommandPayload : SessionPayload
{
    /// <summary>
    /// Creates a new disconnect command payload.
    /// </summary>
    public DisconnectCommandPayload(string reason)
        : base(SessionPayloadType.DisconnectCommand)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Disconnect reason is required.", nameof(reason));
        }

        Reason = reason.Trim();
    }

    /// <summary>
    /// Gets the human-readable reason for the disconnect.
    /// </summary>
    public string Reason { get; }
}

/// <summary>
/// Command payload requesting that one player claim a team slot.
/// </summary>
public sealed record AssignPlayerTeamCommandPayload : SessionPayload
{
    /// <summary>
    /// Creates a new team-assignment command payload.
    /// </summary>
    public AssignPlayerTeamCommandPayload(Guid teamId)
        : base(SessionPayloadType.AssignPlayerTeamCommand)
    {
        if (teamId == Guid.Empty)
        {
            throw new ArgumentException("Team id must be a non-empty GUID.", nameof(teamId));
        }

        TeamId = teamId;
    }

    /// <summary>
    /// Gets the team the participant wants to join.
    /// </summary>
    public Guid TeamId { get; }
}

/// <summary>
/// Command payload requesting that a spectator place one wager.
/// </summary>
public sealed record PlaceBetCommandPayload : SessionPayload
{
    /// <summary>
    /// Creates a new bet-placement command payload.
    /// </summary>
    public PlaceBetCommandPayload(string matchId, Guid predictedWinnerTeamId, int amount)
        : base(SessionPayloadType.PlaceBetCommand)
    {
        if (string.IsNullOrWhiteSpace(matchId))
        {
            throw new ArgumentException("Match id is required.", nameof(matchId));
        }

        if (predictedWinnerTeamId == Guid.Empty)
        {
            throw new ArgumentException("Predicted winner id must be a non-empty GUID.", nameof(predictedWinnerTeamId));
        }

        if (amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Bet amount must be greater than zero.");
        }

        MatchId = matchId.Trim();
        PredictedWinnerTeamId = predictedWinnerTeamId;
        Amount = amount;
    }

    /// <summary>
    /// Gets the bracket match being wagered on.
    /// </summary>
    public string MatchId { get; }

    /// <summary>
    /// Gets the team predicted to win the round.
    /// </summary>
    public Guid PredictedWinnerTeamId { get; }

    /// <summary>
    /// Gets the tournament points being risked.
    /// </summary>
    public int Amount { get; }
}

/// <summary>
/// Command payload requesting that the host starts a combat round.
/// </summary>
public sealed record BeginRoundCommandPayload : SessionPayload
{
    /// <summary>
    /// Creates a new begin-round command payload.
    /// </summary>
    public BeginRoundCommandPayload(string matchId)
        : base(SessionPayloadType.BeginRoundCommand)
    {
        if (string.IsNullOrWhiteSpace(matchId))
        {
            throw new ArgumentException("Match id is required.", nameof(matchId));
        }

        MatchId = matchId.Trim();
    }

    /// <summary>
    /// Gets the ready bracket match to start.
    /// </summary>
    public string MatchId { get; }
}

/// <summary>
/// Carries one evolution decision inside a multiplayer command.
/// </summary>
public sealed record SessionEvolutionChoicePayload
{
    /// <summary>
    /// Creates a new evolution choice payload.
    /// </summary>
    public SessionEvolutionChoicePayload(Guid playerId, string replacementAbilityId, StatBuffType buffType)
    {
        if (playerId == Guid.Empty)
        {
            throw new ArgumentException("Player id must be a non-empty GUID.", nameof(playerId));
        }

        if (string.IsNullOrWhiteSpace(replacementAbilityId))
        {
            throw new ArgumentException("Replacement ability is required.", nameof(replacementAbilityId));
        }

        PlayerId = playerId;
        ReplacementAbilityId = replacementAbilityId.Trim();
        BuffType = buffType;
    }

    /// <summary>
    /// Gets the player receiving the evolution update.
    /// </summary>
    public Guid PlayerId { get; }

    /// <summary>
    /// Gets the replacement ability identifier.
    /// </summary>
    public string ReplacementAbilityId { get; }

    /// <summary>
    /// Gets the persistent stat buff to apply.
    /// </summary>
    public StatBuffType BuffType { get; }
}

/// <summary>
/// Command payload carrying one team's evolution submission.
/// </summary>
public sealed record SubmitEvolutionCommandPayload : SessionPayload
{
    /// <summary>
    /// Creates a new evolution-submission payload.
    /// </summary>
    public SubmitEvolutionCommandPayload(Guid teamId, IReadOnlyList<SessionEvolutionChoicePayload> choices)
        : base(SessionPayloadType.SubmitEvolutionCommand)
    {
        if (teamId == Guid.Empty)
        {
            throw new ArgumentException("Team id must be a non-empty GUID.", nameof(teamId));
        }

        ArgumentNullException.ThrowIfNull(choices);

        TeamId = teamId;
        Choices = choices.Count == 0 ? throw new ArgumentException("At least one evolution choice is required.", nameof(choices)) : choices.ToArray();
    }

    /// <summary>
    /// Gets the team completing the evolution phase.
    /// </summary>
    public Guid TeamId { get; }

    /// <summary>
    /// Gets the submitted player choices.
    /// </summary>
    public IReadOnlyList<SessionEvolutionChoicePayload> Choices { get; }
}

/// <summary>
/// Command payload carrying one participant's latest fighter movement input.
/// </summary>
public sealed record CombatInputCommandPayload : SessionPayload
{
    /// <summary>
    /// Creates a new combat-input payload.
    /// </summary>
    public CombatInputCommandPayload(float movementX, float movementY)
        : base(SessionPayloadType.CombatInputCommand)
    {
        MovementX = movementX;
        MovementY = movementY;
    }

    /// <summary>
    /// Gets the requested horizontal movement component.
    /// </summary>
    public float MovementX { get; }

    /// <summary>
    /// Gets the requested vertical movement component.
    /// </summary>
    public float MovementY { get; }
}

/// <summary>
/// Event payload carrying a fresh host snapshot.
/// </summary>
public sealed record SnapshotEventPayload : SessionPayload
{
    /// <summary>
    /// Creates a new snapshot event payload.
    /// </summary>
    public SnapshotEventPayload(HostSessionSnapshot snapshot)
        : base(SessionPayloadType.SnapshotEvent)
    {
        Snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
    }

    /// <summary>
    /// Gets the latest host snapshot.
    /// </summary>
    public HostSessionSnapshot Snapshot { get; }
}

/// <summary>
/// Event payload indicating the session has ended.
/// </summary>
public sealed record SessionClosedEventPayload : SessionPayload
{
    /// <summary>
    /// Creates a new session-closed payload.
    /// </summary>
    public SessionClosedEventPayload(string reason)
        : base(SessionPayloadType.SessionClosedEvent)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Close reason is required.", nameof(reason));
        }

        Reason = reason.Trim();
    }

    /// <summary>
    /// Gets the close reason emitted by the host.
    /// </summary>
    public string Reason { get; }
}

/// <summary>
/// Wraps one versioned session payload with routing and sequencing metadata.
/// </summary>
public sealed class SessionEnvelope
{
    /// <summary>
    /// Creates a new session envelope.
    /// </summary>
    public SessionEnvelope(
        Guid sessionId,
        string lobbyCode,
        Guid participantId,
        long sequenceNumber,
        DateTimeOffset sentAtUtc,
        SessionPayload payload)
    {
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("Session id must be a non-empty GUID.", nameof(sessionId));
        }

        if (string.IsNullOrWhiteSpace(lobbyCode))
        {
            throw new ArgumentException("Lobby code is required.", nameof(lobbyCode));
        }

        if (participantId == Guid.Empty)
        {
            throw new ArgumentException("Participant id must be a non-empty GUID.", nameof(participantId));
        }

        if (sequenceNumber <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sequenceNumber), "Sequence number must be greater than zero.");
        }

        ArgumentNullException.ThrowIfNull(payload);

        SessionId = sessionId;
        LobbyCode = ValidateJoinCode(lobbyCode);
        ParticipantId = participantId;
        SequenceNumber = sequenceNumber;
        SentAtUtc = sentAtUtc;
        Payload = payload;
    }

    /// <summary>
    /// Gets the unique session id.
    /// </summary>
    public Guid SessionId { get; }

    /// <summary>
    /// Gets the four-digit lobby code.
    /// </summary>
    public string LobbyCode { get; }

    /// <summary>
    /// Gets the participant who sent this envelope.
    /// </summary>
    public Guid ParticipantId { get; }

    /// <summary>
    /// Gets the monotonic sequence number for this participant.
    /// </summary>
    public long SequenceNumber { get; }

    /// <summary>
    /// Gets when the payload was sent.
    /// </summary>
    public DateTimeOffset SentAtUtc { get; }

    /// <summary>
    /// Gets the contained session payload.
    /// </summary>
    public SessionPayload Payload { get; }

    private static string ValidateJoinCode(string joinCode)
    {
        var trimmed = joinCode.Trim();
        if (trimmed.Length != 4 || !trimmed.All(char.IsDigit))
        {
            throw new ArgumentException("Lobby code must be a four-digit value.", nameof(joinCode));
        }

        return trimmed;
    }
}

/// <summary>
/// Defines one join request sent by a client.
/// </summary>
public sealed class SessionJoinRequest
{
    /// <summary>
    /// Creates a new session join request.
    /// </summary>
    public SessionJoinRequest(
        string joinCode,
        string username,
        SessionParticipantRole requestedRole,
        Guid? reconnectParticipantId = null)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new ArgumentException("Username is required.", nameof(username));
        }

        JoinCode = ValidateJoinCode(joinCode);
        Username = username.Trim();
        RequestedRole = requestedRole;
        ReconnectParticipantId = reconnectParticipantId;
    }

    /// <summary>
    /// Gets the four-digit lobby code.
    /// </summary>
    public string JoinCode { get; }

    /// <summary>
    /// Gets the user name supplied by the joining participant.
    /// </summary>
    public string Username { get; }

    /// <summary>
    /// Gets the role requested by the participant.
    /// </summary>
    public SessionParticipantRole RequestedRole { get; }

    /// <summary>
    /// Gets an optional participant id to reuse during reconnect.
    /// </summary>
    public Guid? ReconnectParticipantId { get; }

    private static string ValidateJoinCode(string joinCode)
    {
        if (string.IsNullOrWhiteSpace(joinCode))
        {
            throw new ArgumentException("Join code is required.", nameof(joinCode));
        }

        var trimmed = joinCode.Trim();
        if (trimmed.Length != 4 || !trimmed.All(char.IsDigit))
        {
            throw new ArgumentException("Join code must be a four-digit value.", nameof(joinCode));
        }

        return trimmed;
    }
}

/// <summary>
/// Represents the result of a join attempt.
/// </summary>
public sealed class SessionJoinResponse
{
    private SessionJoinResponse(
        bool accepted,
        string? rejectionReason,
        Guid? participantId,
        HostSessionSnapshot? snapshot,
        bool reconnected)
    {
        Accepted = accepted;
        RejectionReason = rejectionReason;
        ParticipantId = participantId;
        Snapshot = snapshot;
        Reconnected = reconnected;
    }

    /// <summary>
    /// Gets a value indicating whether the join request succeeded.
    /// </summary>
    public bool Accepted { get; }

    /// <summary>
    /// Gets the rejection reason when the join fails.
    /// </summary>
    public string? RejectionReason { get; }

    /// <summary>
    /// Gets the assigned participant id when the join succeeds.
    /// </summary>
    public Guid? ParticipantId { get; }

    /// <summary>
    /// Gets the session snapshot returned on success.
    /// </summary>
    public HostSessionSnapshot? Snapshot { get; }

    /// <summary>
    /// Gets a value indicating whether the join reused a disconnected participant id.
    /// </summary>
    public bool Reconnected { get; }

    /// <summary>
    /// Creates a successful join response.
    /// </summary>
    public static SessionJoinResponse Success(Guid participantId, HostSessionSnapshot snapshot, bool reconnected)
    {
        if (participantId == Guid.Empty)
        {
            throw new ArgumentException("Participant id must be a non-empty GUID.", nameof(participantId));
        }

        ArgumentNullException.ThrowIfNull(snapshot);
        return new SessionJoinResponse(true, null, participantId, snapshot, reconnected);
    }

    /// <summary>
    /// Creates a rejected join response.
    /// </summary>
    public static SessionJoinResponse Rejected(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Rejection reason is required.", nameof(reason));
        }

        return new SessionJoinResponse(false, reason.Trim(), null, null, false);
    }
}

/// <summary>
/// Represents the result of one host-side command.
/// </summary>
public sealed class SessionCommandResult
{
    private SessionCommandResult(bool succeeded, string message)
    {
        Succeeded = succeeded;
        Message = message;
    }

    /// <summary>
    /// Gets a value indicating whether the command succeeded.
    /// </summary>
    public bool Succeeded { get; }

    /// <summary>
    /// Gets the result message for display/logging.
    /// </summary>
    public string Message { get; }

    /// <summary>
    /// Creates a success result.
    /// </summary>
    public static SessionCommandResult Success(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            throw new ArgumentException("Result message is required.", nameof(message));
        }

        return new SessionCommandResult(true, message.Trim());
    }

    /// <summary>
    /// Creates a failure result.
    /// </summary>
    public static SessionCommandResult Failed(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            throw new ArgumentException("Result message is required.", nameof(message));
        }

        return new SessionCommandResult(false, message.Trim());
    }
}

/// <summary>
/// Read-only snapshot of one host session.
/// </summary>
public sealed record HostSessionSnapshot(
    int SchemaVersion,
    Guid SessionId,
    string JoinCode,
    long Revision,
    SessionStage Stage,
    DateTimeOffset GeneratedAtUtc,
    string? ActiveRoundMatchId,
    IReadOnlyList<Guid> ActiveRoundTeamIds,
    IReadOnlyList<SessionParticipantSnapshot> Participants,
    IReadOnlyList<SessionTeamSnapshot> Teams,
    SessionBracketSnapshot? Bracket,
    IReadOnlyList<SessionSpectatorBalanceSnapshot> SpectatorBalances,
    IReadOnlyList<SessionOpenBetSnapshot> OpenBets,
    IReadOnlyList<Guid> PendingEvolutionTeamIds,
    CombatMatchSnapshot? ActiveCombatSnapshot);

/// <summary>
/// Snapshot of one participant within a host session.
/// </summary>
public sealed record SessionParticipantSnapshot(
    Guid ParticipantId,
    string Username,
    SessionParticipantRole Role,
    SessionParticipantRole PreferredRole,
    Guid? AssignedTeamId,
    RoleType? AssignedTeamRole,
    bool IsConnected,
    bool IsRoundPlaySuspended,
    DateTimeOffset LastHeartbeatAtUtc);

/// <summary>
/// Snapshot of one seeded team.
/// </summary>
public sealed record SessionTeamSnapshot(
    Guid TeamId,
    string TeamName,
    IReadOnlyList<SessionTeamPlayerSnapshot> Players);

/// <summary>
/// Snapshot of one player slot within a team.
/// </summary>
public sealed record SessionTeamPlayerSnapshot(
    Guid PlayerId,
    string Username,
    RoleType Role,
    string CurrentAbilityId,
    IReadOnlyList<StatBuffType> Buffs);

/// <summary>
/// Snapshot of one tournament bracket state.
/// </summary>
public sealed record SessionBracketSnapshot(
    Guid BracketId,
    bool IsCompleted,
    Guid? ChampionTeamId,
    Guid? RunnerUpTeamId,
    Guid? ThirdPlaceTeamId,
    IReadOnlyList<SessionMatchSnapshot> Matches,
    IReadOnlyList<string> ReadyMatchIds);

/// <summary>
/// Snapshot of one bracket match.
/// </summary>
public sealed record SessionMatchSnapshot(
    string MatchId,
    BracketSide Side,
    int Round,
    int Sequence,
    Guid? TeamAId,
    Guid? TeamBId,
    BracketMatchState State,
    Guid? WinnerTeamId,
    Guid? LoserTeamId,
    DateTimeOffset? CompletedAt);

/// <summary>
/// Snapshot of one spectator's tournament balance.
/// </summary>
public sealed record SessionSpectatorBalanceSnapshot(
    Guid SpectatorId,
    string Username,
    int Balance);

/// <summary>
/// Snapshot of one currently open bet.
/// </summary>
public sealed record SessionOpenBetSnapshot(
    Guid BetId,
    Guid SpectatorId,
    string SpectatorUsername,
    string MatchId,
    Guid PredictedWinnerTeamId,
    int Amount);