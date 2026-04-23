using System.Numerics;

namespace Arena.Infrastructure.Multiplayer;

/// <summary>
/// Manages one client participant connection to a host-authoritative session.
/// </summary>
public sealed class MultiplayerClientSessionService : IDisposable
{
    private readonly IMultiplayerSessionTransport transport;
    private IDisposable? subscription;

    private bool isConnected;
    private long outboundSequence;

    /// <summary>
    /// Creates a new multiplayer client session service.
    /// </summary>
    public MultiplayerClientSessionService(IMultiplayerSessionTransport transport)
    {
        this.transport = transport ?? throw new ArgumentNullException(nameof(transport));
    }

    /// <summary>
    /// Raised when the client receives a newer host snapshot.
    /// </summary>
    public event EventHandler<HostSessionSnapshot>? SnapshotUpdated;

    /// <summary>
    /// Raised when the host closes the current session.
    /// </summary>
    public event EventHandler<string>? SessionClosed;

    /// <summary>
    /// Raised when the host publishes combat state updates.
    /// </summary>
    public event EventHandler<SessionCombatStateSnapshot>? CombatStateUpdated;

    /// <summary>
    /// Gets the latest host snapshot known to this client.
    /// </summary>
    public HostSessionSnapshot? CurrentSnapshot { get; private set; }

    /// <summary>
    /// Gets the active join code once connected.
    /// </summary>
    public string JoinCode { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the last status or error message produced by this client service.
    /// </summary>
    public string LastStatusMessage { get; private set; } = "Not connected.";

    /// <summary>
    /// Gets the active participant id once connected.
    /// </summary>
    public Guid ParticipantId { get; private set; }

    /// <summary>
    /// Gets the role used by this client in the session.
    /// </summary>
    public SessionParticipantRole Role { get; private set; }

    /// <summary>
    /// Gets the active session id once connected.
    /// </summary>
    public Guid SessionId { get; private set; }

    /// <summary>
    /// Gets a value indicating whether this client is connected.
    /// </summary>
    public bool IsConnected => isConnected;

    /// <summary>
    /// Disposes the current transport subscription.
    /// </summary>
    public void Dispose()
    {
        subscription?.Dispose();
        subscription = null;
    }

    /// <summary>
    /// Disconnects the current client from the active host session.
    /// </summary>
    public SessionCommandResult Disconnect(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Disconnect reason is required.", nameof(reason));
        }

        if (!isConnected)
        {
            LastStatusMessage = "Disconnect ignored because the client is not connected.";
            return SessionCommandResult.Failed(LastStatusMessage);
        }

        var result = SendCommand(new DisconnectCommandPayload(reason.Trim()));
        if (result.Succeeded)
        {
            isConnected = false;
            LastStatusMessage = "Client disconnected from host session.";
            Dispose();
        }

        return result;
    }

    /// <summary>
    /// Joins a host session using join code and participant role.
    /// </summary>
    public SessionJoinResponse Join(
        string username,
        string joinCode,
        SessionParticipantRole role,
        Guid? reconnectParticipantId = null)
    {
        if (isConnected)
        {
            throw new InvalidOperationException("Disconnect the current session before joining a new one.");
        }

        var request = new SessionJoinRequest(joinCode, username, role, reconnectParticipantId);
        var response = transport.Join(request);

        if (!response.Accepted)
        {
            LastStatusMessage = response.RejectionReason ?? "Join failed.";
            return response;
        }

        SessionId = response.Snapshot!.SessionId;
        JoinCode = response.Snapshot.JoinCode;
        ParticipantId = response.ParticipantId!.Value;
        UpdateCurrentSnapshot(response.Snapshot, role, response.Reconnected ? "Reconnected to host session." : "Joined host session.");
        isConnected = true;
        outboundSequence = 0;

        subscription = transport.Subscribe(ParticipantId, HandleInboundEnvelope);
        return response;
    }

    /// <summary>
    /// Claims a team slot for the connected player participant.
    /// </summary>
    public SessionCommandResult AssignToTeam(Guid teamId)
    {
        EnsureConnected();
        return SendCommand(new AssignPlayerTeamCommandPayload(teamId));
    }

    /// <summary>
    /// Starts one ready combat round. Host only.
    /// </summary>
    public SessionCommandResult BeginRound(string matchId)
    {
        EnsureConnected();
        return SendCommand(new BeginRoundCommandPayload(matchId));
    }

    /// <summary>
    /// Requests a fresh snapshot from the host.
    /// </summary>
    public HostSessionSnapshot RequestResync()
    {
        EnsureConnected();
        UpdateCurrentSnapshot(transport.GetSnapshot(JoinCode, ParticipantId), Role, "Snapshot resync completed.");
        SnapshotUpdated?.Invoke(this, CurrentSnapshot!);
        return CurrentSnapshot!;
    }

    /// <summary>
    /// Places one spectator wager for the active tournament.
    /// </summary>
    public SessionCommandResult PlaceBet(string matchId, Guid predictedWinnerTeamId, int amount)
    {
        EnsureConnected();
        return SendCommand(new PlaceBetCommandPayload(matchId, predictedWinnerTeamId, amount));
    }

    /// <summary>
    /// Sends a heartbeat command to the host.
    /// </summary>
    public SessionCommandResult SendHeartbeat()
    {
        EnsureConnected();
        return SendCommand(new HeartbeatCommandPayload());
    }

    /// <summary>
    /// Sends the latest fighter movement input for this participant.
    /// </summary>
    public SessionCommandResult SendCombatInput(Vector2 movement)
    {
        EnsureConnected();
        return SendCommand(new CombatInputCommandPayload(movement.X, movement.Y));
    }

    /// <summary>
    /// Sends a start-tournament command to the host.
    /// </summary>
    public SessionCommandResult StartTournament()
    {
        EnsureConnected();
        return SendCommand(new StartTournamentCommandPayload());
    }

    /// <summary>
    /// Sends a team-assignment request for this participant.
    /// </summary>
    public SessionCommandResult AssignPlayerToTeam(Guid teamId)
    {
        EnsureConnected();
        return SendCommand(new AssignPlayerToTeamCommandPayload(teamId));
    }

    /// <summary>
    /// Sends one place-bet command to the host.
    /// </summary>
    public SessionCommandResult PlaceBet(string matchId, Guid predictedWinnerTeamId, int amount)
    {
        EnsureConnected();
        return SendCommand(new PlaceBetCommandPayload(matchId, predictedWinnerTeamId, amount));
    }

    /// <summary>
    /// Sends evolution choices for one team.
    /// </summary>
    public SessionCommandResult SubmitEvolution(Guid teamId, IEnumerable<SessionEvolutionChoiceSnapshot> choices)
    {
        EnsureConnected();
        return SendCommand(new SubmitEvolutionCommandPayload(teamId, choices));
    }

    /// <summary>
    /// Sends one participant input sample to the host combat authority.
    /// </summary>
    public SessionCommandResult SendCombatInput(long inputSequence, float meleeMoveX, float meleeMoveY, float rangedMoveX, float rangedMoveY)
    {
        EnsureConnected();
        return SendCommand(new CombatInputCommandPayload(inputSequence, meleeMoveX, meleeMoveY, rangedMoveX, rangedMoveY));
    }

    private void EnsureConnected()
    {
        if (!isConnected)
        {
            throw new InvalidOperationException("The client is not connected to a host session.");
        }
    }

    private void HandleInboundEnvelope(SessionEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        if (envelope.SessionId != SessionId)
        {
            return;
        }

        switch (envelope.Payload)
        {
            case SnapshotEventPayload snapshotPayload:
                UpdateCurrentSnapshot(snapshotPayload.Snapshot, Role, "Received snapshot update from host.");
                SnapshotUpdated?.Invoke(this, snapshotPayload.Snapshot);
                break;

            case SessionClosedEventPayload closedPayload:
                isConnected = false;
                LastStatusMessage = closedPayload.Reason;
                SessionClosed?.Invoke(this, closedPayload.Reason);
                Dispose();
                break;

            case CombatSnapshotEventPayload combatPayload:
                LastStatusMessage = "Received combat state update from host.";
                CombatStateUpdated?.Invoke(this, combatPayload.CombatState);
                break;
        }
    }

    private SessionCommandResult SendCommand(SessionPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var envelope = new SessionEnvelope(
            SessionId,
            JoinCode,
            ParticipantId,
            Interlocked.Increment(ref outboundSequence),
            DateTimeOffset.UtcNow,
            payload);

        var result = transport.SendEnvelope(envelope);
        LastStatusMessage = result.Message;
        return result;
    }
}