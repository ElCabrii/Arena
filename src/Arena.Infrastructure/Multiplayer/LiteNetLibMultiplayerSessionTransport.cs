using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Arena.Infrastructure.Multiplayer;

/// <summary>
/// Implements host/client multiplayer transport using LiteNetLib with manual endpoint configuration.
/// </summary>
public sealed class LiteNetLibMultiplayerSessionTransport : IMultiplayerSessionTransport, IDisposable
{
    private const string WireTypeJoinRequest = "join-request";
    private const string WireTypeJoinResponse = "join-response";
    private const string WireTypeEnvelopeRequest = "envelope-request";
    private const string WireTypeEnvelopeResponse = "envelope-response";
    private const string WireTypeSnapshotRequest = "snapshot-request";
    private const string WireTypeSnapshotResponse = "snapshot-response";
    private const string WireTypeDisconnectRequest = "disconnect-request";
    private const string WireTypeDisconnectResponse = "disconnect-response";
    private const string WireTypeShutdownRequest = "shutdown-request";
    private const string WireTypeShutdownResponse = "shutdown-response";
    private const string WireTypeServerEnvelope = "server-envelope";
    private const string WireTypeErrorResponse = "error-response";

    private readonly object gate = new();
    private readonly EventBasedNetListener listener;
    private readonly NetManager netManager;
    private readonly LiteNetLibTransportOptions options;
    private readonly JsonSerializerOptions serializerOptions = new(JsonSerializerDefaults.Web);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<WireMessage>> pendingResponses = new(StringComparer.Ordinal);

    private readonly Dictionary<Guid, List<Action<SessionEnvelope>>> participantSubscribers = [];

    private readonly Dictionary<Guid, NetPeer> participantPeers = [];
    private readonly Dictionary<int, Guid> peerParticipants = [];

    private CancellationTokenSource? pumpCancellationTokenSource;
    private Task? pumpTask;
    private MultiplayerHostSessionCoordinator? registeredHostSession;
    private NetPeer? serverPeer;
    private bool disposed;

    /// <summary>
    /// Creates a new LiteNetLib transport instance.
    /// </summary>
    public LiteNetLibMultiplayerSessionTransport(LiteNetLibTransportOptions options)
    {
        this.options = options ?? throw new ArgumentNullException(nameof(options));

        if (string.IsNullOrWhiteSpace(this.options.ConnectionKey))
        {
            throw new ArgumentException("Connection key is required.", nameof(options));
        }

        if (this.options.RequestTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Request timeout must be greater than zero.");
        }

        if (this.options.PollInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Poll interval must be greater than zero.");
        }

        listener = new EventBasedNetListener();
        listener.ConnectionRequestEvent += OnConnectionRequest;
        listener.NetworkReceiveEvent += OnNetworkReceive;
        listener.PeerDisconnectedEvent += OnPeerDisconnected;

        netManager = new NetManager(listener)
        {
            AutoRecycle = true,
            UnconnectedMessagesEnabled = false
        };
    }

    /// <summary>
    /// Registers a host session so clients can resolve it by join code.
    /// </summary>
    public void RegisterHost(MultiplayerHostSessionCoordinator hostSession)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(hostSession);

        if (options.Mode != LiteNetLibTransportMode.Host)
        {
            throw new InvalidOperationException("RegisterHost can only be called in host transport mode.");
        }

        lock (gate)
        {
            if (registeredHostSession is not null)
            {
                throw new InvalidOperationException("A host session has already been registered for this transport instance.");
            }

            registeredHostSession = hostSession;
            registeredHostSession.SnapshotUpdated += OnHostSnapshotUpdated;
            registeredHostSession.SessionClosed += OnHostSessionClosed;
        }

        EnsureTransportStarted();
    }

    /// <summary>
    /// Attempts to join a host session.
    /// </summary>
    public SessionJoinResponse Join(SessionJoinRequest request)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(request);

        if (options.Mode != LiteNetLibTransportMode.Client)
        {
            throw new InvalidOperationException("Join can only be called in client transport mode.");
        }

        try
        {
            var response = SendRequest<JoinRequestDto, JoinResponseDto>(
                WireTypeJoinRequest,
                WireTypeJoinResponse,
                new JoinRequestDto(request.JoinCode, request.Username, request.RequestedRole, request.ReconnectParticipantId));

            if (!response.Accepted)
            {
                return SessionJoinResponse.Rejected(response.RejectionReason ?? "Join failed.");
            }

            if (!response.ParticipantId.HasValue || response.Snapshot is null)
            {
                return SessionJoinResponse.Rejected("Join failed because the host returned an incomplete response.");
            }

            return SessionJoinResponse.Success(response.ParticipantId.Value, response.Snapshot, response.Reconnected);
        }
        catch (Exception exception)
        {
            return SessionJoinResponse.Rejected(exception.Message);
        }
    }

    /// <summary>
    /// Sends one command envelope from a client to the host.
    /// </summary>
    public SessionCommandResult SendEnvelope(SessionEnvelope envelope)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(envelope);

        if (options.Mode != LiteNetLibTransportMode.Client)
        {
            throw new InvalidOperationException("SendEnvelope can only be called in client transport mode.");
        }

        try
        {
            var response = SendRequest<EnvelopeRequestDto, CommandResultDto>(
                WireTypeEnvelopeRequest,
                WireTypeEnvelopeResponse,
                new EnvelopeRequestDto(ToEnvelopeDto(envelope)));

            return response.Succeeded
                ? SessionCommandResult.Success(response.Message)
                : SessionCommandResult.Failed(response.Message);
        }
        catch (Exception exception)
        {
            return SessionCommandResult.Failed(exception.Message);
        }
    }

    /// <summary>
    /// Resolves the current host snapshot for a participant.
    /// </summary>
    public HostSessionSnapshot GetSnapshot(string joinCode, Guid participantId)
    {
        ThrowIfDisposed();

        if (options.Mode != LiteNetLibTransportMode.Client)
        {
            throw new InvalidOperationException("GetSnapshot can only be called in client transport mode.");
        }

        if (participantId == Guid.Empty)
        {
            throw new ArgumentException("Participant id must be a non-empty GUID.", nameof(participantId));
        }

        var response = SendRequest<SnapshotRequestDto, SnapshotResponseDto>(
            WireTypeSnapshotRequest,
            WireTypeSnapshotResponse,
            new SnapshotRequestDto(joinCode, participantId));

        if (!response.Succeeded || response.Snapshot is null)
        {
            throw new InvalidOperationException(response.Message ?? "Snapshot request failed.");
        }

        return response.Snapshot;
    }

    /// <summary>
    /// Disconnects a participant from an active host session.
    /// </summary>
    public SessionCommandResult Disconnect(string joinCode, Guid participantId, string reason)
    {
        ThrowIfDisposed();

        if (options.Mode != LiteNetLibTransportMode.Client)
        {
            throw new InvalidOperationException("Disconnect can only be called in client transport mode.");
        }

        if (participantId == Guid.Empty)
        {
            throw new ArgumentException("Participant id must be a non-empty GUID.", nameof(participantId));
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Disconnect reason is required.", nameof(reason));
        }

        try
        {
            var response = SendRequest<DisconnectRequestDto, CommandResultDto>(
                WireTypeDisconnectRequest,
                WireTypeDisconnectResponse,
                new DisconnectRequestDto(joinCode, participantId, reason.Trim()));

            return response.Succeeded
                ? SessionCommandResult.Success(response.Message)
                : SessionCommandResult.Failed(response.Message);
        }
        catch (Exception exception)
        {
            return SessionCommandResult.Failed(exception.Message);
        }
    }

    /// <summary>
    /// Shuts down an active host session.
    /// </summary>
    public SessionCommandResult ShutdownHost(string joinCode, string reason)
    {
        ThrowIfDisposed();

        if (options.Mode != LiteNetLibTransportMode.Client)
        {
            throw new InvalidOperationException("ShutdownHost can only be called in client transport mode.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Shutdown reason is required.", nameof(reason));
        }

        try
        {
            var response = SendRequest<ShutdownRequestDto, CommandResultDto>(
                WireTypeShutdownRequest,
                WireTypeShutdownResponse,
                new ShutdownRequestDto(joinCode, reason.Trim()));

            return response.Succeeded
                ? SessionCommandResult.Success(response.Message)
                : SessionCommandResult.Failed(response.Message);
        }
        catch (Exception exception)
        {
            return SessionCommandResult.Failed(exception.Message);
        }
    }

    /// <summary>
    /// Subscribes to envelopes addressed to a participant.
    /// </summary>
    public IDisposable Subscribe(Guid participantId, Action<SessionEnvelope> onEnvelope)
    {
        ThrowIfDisposed();

        if (options.Mode != LiteNetLibTransportMode.Client)
        {
            throw new InvalidOperationException("Subscribe can only be called in client transport mode.");
        }

        if (participantId == Guid.Empty)
        {
            throw new ArgumentException("Participant id must be a non-empty GUID.", nameof(participantId));
        }

        ArgumentNullException.ThrowIfNull(onEnvelope);

        lock (gate)
        {
            if (!participantSubscribers.TryGetValue(participantId, out var callbacks))
            {
                callbacks = [];
                participantSubscribers.Add(participantId, callbacks);
            }

            callbacks.Add(onEnvelope);
        }

        return new Subscription(() => RemoveSubscriber(participantId, onEnvelope));
    }

    /// <summary>
    /// Releases network resources used by this transport.
    /// </summary>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;

        lock (gate)
        {
            if (registeredHostSession is not null)
            {
                registeredHostSession.SnapshotUpdated -= OnHostSnapshotUpdated;
                registeredHostSession.SessionClosed -= OnHostSessionClosed;
                registeredHostSession = null;
            }
        }

        listener.ConnectionRequestEvent -= OnConnectionRequest;
        listener.NetworkReceiveEvent -= OnNetworkReceive;
        listener.PeerDisconnectedEvent -= OnPeerDisconnected;

        if (pumpCancellationTokenSource is not null)
        {
            pumpCancellationTokenSource.Cancel();
        }

        if (pumpTask is not null)
        {
            try
            {
                pumpTask.GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                // Ignore cancellation during shutdown.
            }
        }

        netManager.Stop();

        foreach (var pending in pendingResponses.Values)
        {
            pending.TrySetException(new ObjectDisposedException(nameof(LiteNetLibMultiplayerSessionTransport)));
        }

        pendingResponses.Clear();

        pumpCancellationTokenSource?.Dispose();
    }

    private static SessionEnvelopeDto ToEnvelopeDto(SessionEnvelope envelope)
    {
        var dto = new SessionEnvelopeDto
        {
            SessionId = envelope.SessionId,
            LobbyCode = envelope.LobbyCode,
            ParticipantId = envelope.ParticipantId,
            SequenceNumber = envelope.SequenceNumber,
            SentAtUtc = envelope.SentAtUtc,
            PayloadType = envelope.Payload.PayloadType
        };

        switch (envelope.Payload)
        {
            case AssignPlayerToTeamCommandPayload assignPlayer:
                dto.TeamId = assignPlayer.TeamId;
                break;

            case PlaceBetCommandPayload placeBet:
                dto.MatchId = placeBet.MatchId;
                dto.TeamId = placeBet.PredictedWinnerTeamId;
                dto.Amount = placeBet.Amount;
                break;

            case SubmitEvolutionCommandPayload submitEvolution:
                dto.TeamId = submitEvolution.TeamId;
                dto.EvolutionChoices = submitEvolution.Choices.ToArray();
                break;

            case CombatInputCommandPayload combatInput:
                dto.InputSequence = combatInput.InputSequence;
                dto.MeleeMoveX = combatInput.MeleeMoveX;
                dto.MeleeMoveY = combatInput.MeleeMoveY;
                dto.RangedMoveX = combatInput.RangedMoveX;
                dto.RangedMoveY = combatInput.RangedMoveY;
                break;

            case DisconnectCommandPayload disconnect:
                dto.Reason = disconnect.Reason;
                break;

            case AssignPlayerTeamCommandPayload assignTeam:
                dto.TeamId = assignTeam.TeamId;
                break;

            case PlaceBetCommandPayload placeBet:
                dto.MatchId = placeBet.MatchId;
                dto.PredictedWinnerTeamId = placeBet.PredictedWinnerTeamId;
                dto.Amount = placeBet.Amount;
                break;

            case BeginRoundCommandPayload beginRound:
                dto.MatchId = beginRound.MatchId;
                break;

            case SubmitEvolutionCommandPayload submitEvolution:
                dto.TeamId = submitEvolution.TeamId;
                dto.Choices = submitEvolution.Choices.ToArray();
                break;

            case CombatInputCommandPayload combatInput:
                dto.MovementX = combatInput.MovementX;
                dto.MovementY = combatInput.MovementY;
                break;

            case SnapshotEventPayload snapshot:
                dto.Snapshot = snapshot.Snapshot;
                break;

            case SessionClosedEventPayload closed:
                dto.Reason = closed.Reason;
                break;

            case CombatSnapshotEventPayload combatSnapshot:
                dto.CombatState = combatSnapshot.CombatState;
                break;
        }

        return dto;
    }

    private static SessionEnvelope ToEnvelope(SessionEnvelopeDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        SessionPayload payload = dto.PayloadType switch
        {
            SessionPayloadType.StartTournamentCommand => new StartTournamentCommandPayload(),
            SessionPayloadType.HeartbeatCommand => new HeartbeatCommandPayload(),
            SessionPayloadType.DisconnectCommand => new DisconnectCommandPayload(dto.Reason ?? throw new InvalidOperationException("Disconnect reason is required.")),
            SessionPayloadType.AssignPlayerTeamCommand => new AssignPlayerTeamCommandPayload(dto.TeamId ?? throw new InvalidOperationException("Team id is required.")),
            SessionPayloadType.PlaceBetCommand => new PlaceBetCommandPayload(
                dto.MatchId ?? throw new InvalidOperationException("Match id is required."),
                dto.PredictedWinnerTeamId ?? throw new InvalidOperationException("Predicted winner id is required."),
                dto.Amount ?? throw new InvalidOperationException("Bet amount is required.")),
            SessionPayloadType.BeginRoundCommand => new BeginRoundCommandPayload(dto.MatchId ?? throw new InvalidOperationException("Match id is required.")),
            SessionPayloadType.SubmitEvolutionCommand => new SubmitEvolutionCommandPayload(
                dto.TeamId ?? throw new InvalidOperationException("Team id is required."),
                dto.Choices ?? throw new InvalidOperationException("Evolution choices are required.")),
            SessionPayloadType.CombatInputCommand => new CombatInputCommandPayload(
                dto.MovementX ?? throw new InvalidOperationException("Movement X is required."),
                dto.MovementY ?? throw new InvalidOperationException("Movement Y is required.")),
            SessionPayloadType.SnapshotEvent => new SnapshotEventPayload(dto.Snapshot ?? throw new InvalidOperationException("Snapshot payload is required.")),
            SessionPayloadType.SessionClosedEvent => new SessionClosedEventPayload(dto.Reason ?? throw new InvalidOperationException("Close reason is required.")),
            SessionPayloadType.AssignPlayerToTeamCommand => new AssignPlayerToTeamCommandPayload(dto.TeamId ?? throw new InvalidOperationException("Team id is required.")),
            SessionPayloadType.PlaceBetCommand => new PlaceBetCommandPayload(dto.MatchId ?? throw new InvalidOperationException("Match id is required."), dto.TeamId ?? throw new InvalidOperationException("Predicted winner team id is required."), dto.Amount ?? throw new InvalidOperationException("Bet amount is required.")),
            SessionPayloadType.SubmitEvolutionCommand => new SubmitEvolutionCommandPayload(dto.TeamId ?? throw new InvalidOperationException("Team id is required."), dto.EvolutionChoices ?? Array.Empty<SessionEvolutionChoiceSnapshot>()),
            SessionPayloadType.CombatInputCommand => new CombatInputCommandPayload(dto.InputSequence ?? throw new InvalidOperationException("Input sequence is required."), dto.MeleeMoveX ?? 0f, dto.MeleeMoveY ?? 0f, dto.RangedMoveX ?? 0f, dto.RangedMoveY ?? 0f),
            SessionPayloadType.CombatSnapshotEvent => new CombatSnapshotEventPayload(dto.CombatState ?? throw new InvalidOperationException("Combat state payload is required.")),
            _ => throw new InvalidOperationException($"Unsupported payload type '{dto.PayloadType}'.")
        };

        return new SessionEnvelope(
            dto.SessionId,
            dto.LobbyCode,
            dto.ParticipantId,
            dto.SequenceNumber,
            dto.SentAtUtc,
            payload);
    }

    private void DispatchEnvelopeToSubscribers(SessionEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        List<Action<SessionEnvelope>> callbacks;
        lock (gate)
        {
            callbacks = participantSubscribers.Values.SelectMany(entry => entry).ToList();
        }

        foreach (var callback in callbacks)
        {
            callback(envelope);
        }
    }

    private void EnsureClientConnected()
    {
        EnsureTransportStarted();

        if (serverPeer is not null && serverPeer.ConnectionState == ConnectionState.Connected)
        {
            return;
        }

        serverPeer = netManager.Connect(options.HostAddress, options.HostPort, options.ConnectionKey);
        if (serverPeer is null)
        {
            throw new InvalidOperationException("Unable to initialize LiteNetLib connection to the configured host endpoint.");
        }

        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < options.RequestTimeout)
        {
            if (serverPeer.ConnectionState == ConnectionState.Connected)
            {
                return;
            }

            if (serverPeer.ConnectionState == ConnectionState.Disconnected)
            {
                break;
            }

            Thread.Sleep(10);
        }

        throw new TimeoutException("Connection to host endpoint timed out.");
    }

    private void EnsureTransportStarted()
    {
        if (pumpTask is not null)
        {
            return;
        }

        var started = options.Mode == LiteNetLibTransportMode.Host
            ? netManager.Start(options.ListenPort)
            : netManager.Start();

        if (!started)
        {
            throw new InvalidOperationException("LiteNetLib transport could not be started.");
        }

        pumpCancellationTokenSource = new CancellationTokenSource();
        pumpTask = Task.Run(() => PollLoopAsync(pumpCancellationTokenSource.Token));
    }

    private void HandleHostRequest(NetPeer peer, WireMessage message)
    {
        ArgumentNullException.ThrowIfNull(peer);
        ArgumentNullException.ThrowIfNull(message);

        if (registeredHostSession is null)
        {
            SendWireMessage(peer, WireTypeErrorResponse, message.CorrelationId, "No host session is registered.");
            return;
        }

        try
        {
            switch (message.Type)
            {
                case WireTypeJoinRequest:
                    HandleJoinRequest(peer, message);
                    break;

                case WireTypeEnvelopeRequest:
                    HandleEnvelopeRequest(peer, message);
                    break;

                case WireTypeSnapshotRequest:
                    HandleSnapshotRequest(peer, message);
                    break;

                case WireTypeDisconnectRequest:
                    HandleDisconnectRequest(peer, message);
                    break;

                case WireTypeShutdownRequest:
                    HandleShutdownRequest(peer, message);
                    break;

                default:
                    SendWireMessage(peer, WireTypeErrorResponse, message.CorrelationId, $"Unsupported request type '{message.Type}'.");
                    break;
            }
        }
        catch (Exception exception)
        {
            SendWireMessage(peer, WireTypeErrorResponse, message.CorrelationId, exception.Message);
        }
    }

    private void HandleJoinRequest(NetPeer peer, WireMessage message)
    {
        var requestDto = Deserialize<JoinRequestDto>(message.Payload);
        var joinRequest = new SessionJoinRequest(
            requestDto.JoinCode,
            requestDto.Username,
            requestDto.RequestedRole,
            requestDto.ReconnectParticipantId);

        var response = registeredHostSession!.JoinParticipant(joinRequest);
        if (response.Accepted && response.ParticipantId.HasValue)
        {
            lock (gate)
            {
                peerParticipants[peer.Id] = response.ParticipantId.Value;
                participantPeers[response.ParticipantId.Value] = peer;
            }
        }

        var responseDto = new JoinResponseDto(
            response.Accepted,
            response.RejectionReason,
            response.ParticipantId,
            response.Snapshot,
            response.Reconnected);

        SendWireMessage(peer, WireTypeJoinResponse, message.CorrelationId, responseDto);
    }

    private void HandleEnvelopeRequest(NetPeer peer, WireMessage message)
    {
        var requestDto = Deserialize<EnvelopeRequestDto>(message.Payload);
        var commandEnvelope = ToEnvelope(requestDto.Envelope);
        var commandResult = registeredHostSession!.HandleEnvelope(commandEnvelope);

        var responseDto = new CommandResultDto(commandResult.Succeeded, commandResult.Message);
        SendWireMessage(peer, WireTypeEnvelopeResponse, message.CorrelationId, responseDto);
    }

    private void HandleSnapshotRequest(NetPeer peer, WireMessage message)
    {
        var requestDto = Deserialize<SnapshotRequestDto>(message.Payload);

        try
        {
            var snapshot = registeredHostSession!.GetSnapshot(requestDto.ParticipantId);
            SendWireMessage(
                peer,
                WireTypeSnapshotResponse,
                message.CorrelationId,
                new SnapshotResponseDto(true, "Snapshot retrieved.", snapshot));
        }
        catch (Exception exception)
        {
            SendWireMessage(
                peer,
                WireTypeSnapshotResponse,
                message.CorrelationId,
                new SnapshotResponseDto(false, exception.Message, null));
        }
    }

    private void HandleDisconnectRequest(NetPeer peer, WireMessage message)
    {
        var requestDto = Deserialize<DisconnectRequestDto>(message.Payload);
        var result = registeredHostSession!.DisconnectParticipant(requestDto.ParticipantId, requestDto.Reason);

        if (result.Succeeded)
        {
            lock (gate)
            {
                if (peerParticipants.TryGetValue(peer.Id, out var participantId))
                {
                    participantPeers.Remove(participantId);
                    peerParticipants.Remove(peer.Id);
                }
            }
        }

        SendWireMessage(peer, WireTypeDisconnectResponse, message.CorrelationId, new CommandResultDto(result.Succeeded, result.Message));
    }

    private void HandleShutdownRequest(NetPeer peer, WireMessage message)
    {
        var requestDto = Deserialize<ShutdownRequestDto>(message.Payload);
        var result = registeredHostSession!.Shutdown(requestDto.Reason);
        SendWireMessage(peer, WireTypeShutdownResponse, message.CorrelationId, new CommandResultDto(result.Succeeded, result.Message));
    }

    private async Task PollLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            netManager.PollEvents();
            await Task.Delay(options.PollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    private void OnConnectionRequest(ConnectionRequest request)
    {
        if (options.Mode != LiteNetLibTransportMode.Host)
        {
            request.Reject();
            return;
        }

        request.AcceptIfKey(options.ConnectionKey);
    }

    private void OnHostSessionClosed(object? sender, string reason)
    {
        SessionClosedEventPayload payload = new(reason);
        var envelope = registeredHostSession!.CreateServerEnvelope(payload);
        var envelopeDto = ToEnvelopeDto(envelope);

        NetPeer[] peers;
        lock (gate)
        {
            peers = participantPeers.Values.Distinct().ToArray();
        }

        foreach (var peer in peers)
        {
            SendWireMessage(peer, WireTypeServerEnvelope, string.Empty, envelopeDto);
        }
    }

    private void OnHostSnapshotUpdated(object? sender, HostSessionSnapshot snapshot)
    {
        SnapshotEventPayload payload = new(snapshot);
        var envelope = registeredHostSession!.CreateServerEnvelope(payload);
        var envelopeDto = ToEnvelopeDto(envelope);

        SessionEnvelopeDto? combatEnvelopeDto = null;
        if (snapshot.CombatState is not null)
        {
            var combatEnvelope = registeredHostSession.CreateServerEnvelope(new CombatSnapshotEventPayload(snapshot.CombatState));
            combatEnvelopeDto = ToEnvelopeDto(combatEnvelope);
        }

        NetPeer[] peers;
        lock (gate)
        {
            peers = participantPeers.Values.Distinct().ToArray();
        }

        foreach (var peer in peers)
        {
            SendWireMessage(peer, WireTypeServerEnvelope, string.Empty, envelopeDto);
            if (combatEnvelopeDto is not null)
            {
                SendWireMessage(peer, WireTypeServerEnvelope, string.Empty, combatEnvelopeDto);
            }
        }
    }

    private void OnNetworkReceive(NetPeer peer, NetPacketReader reader, byte channelNumber, DeliveryMethod deliveryMethod)
    {
        var wireJson = reader.GetString();
        var wireMessage = Deserialize<WireMessage>(wireJson);

        if (options.Mode == LiteNetLibTransportMode.Host)
        {
            HandleHostRequest(peer, wireMessage);
            return;
        }

        if (string.Equals(wireMessage.Type, WireTypeServerEnvelope, StringComparison.Ordinal))
        {
            var envelopeDto = Deserialize<SessionEnvelopeDto>(wireMessage.Payload);
            var envelope = ToEnvelope(envelopeDto);
            DispatchEnvelopeToSubscribers(envelope);
            return;
        }

        if (!string.IsNullOrWhiteSpace(wireMessage.CorrelationId) &&
            pendingResponses.TryRemove(wireMessage.CorrelationId, out var pendingResponse))
        {
            pendingResponse.TrySetResult(wireMessage);
        }
    }

    private void OnPeerDisconnected(NetPeer peer, DisconnectInfo disconnectInfo)
    {
        if (options.Mode == LiteNetLibTransportMode.Client)
        {
            serverPeer = null;
            return;
        }

        if (registeredHostSession is null)
        {
            return;
        }

        Guid? participantId = null;
        lock (gate)
        {
            if (peerParticipants.TryGetValue(peer.Id, out var id))
            {
                participantId = id;
                peerParticipants.Remove(peer.Id);
                participantPeers.Remove(id);
            }
        }

        if (participantId.HasValue)
        {
            registeredHostSession.DisconnectParticipant(participantId.Value, "Transport disconnected.");
        }
    }

    private void RemoveSubscriber(Guid participantId, Action<SessionEnvelope> callback)
    {
        lock (gate)
        {
            if (!participantSubscribers.TryGetValue(participantId, out var callbacks))
            {
                return;
            }

            callbacks.Remove(callback);
            if (callbacks.Count == 0)
            {
                participantSubscribers.Remove(participantId);
            }
        }
    }

    private TResponse SendRequest<TRequest, TResponse>(string requestType, string expectedResponseType, TRequest request)
    {
        EnsureClientConnected();

        var correlationId = Guid.NewGuid().ToString("N");
        var pendingResponse = new TaskCompletionSource<WireMessage>(TaskCreationOptions.RunContinuationsAsynchronously);

        if (!pendingResponses.TryAdd(correlationId, pendingResponse))
        {
            throw new InvalidOperationException("Unable to register pending request response callback.");
        }

        SendWireMessage(serverPeer!, requestType, correlationId, request!);

        if (!pendingResponse.Task.Wait(options.RequestTimeout))
        {
            pendingResponses.TryRemove(correlationId, out _);
            throw new TimeoutException($"Request '{requestType}' timed out.");
        }

        var response = pendingResponse.Task.Result;
        if (string.Equals(response.Type, WireTypeErrorResponse, StringComparison.Ordinal))
        {
            var message = Deserialize<string>(response.Payload);
            throw new InvalidOperationException(message);
        }

        if (!string.Equals(response.Type, expectedResponseType, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Expected response '{expectedResponseType}' but received '{response.Type}'.");
        }

        return Deserialize<TResponse>(response.Payload);
    }

    private void SendWireMessage(NetPeer peer, string type, string correlationId, object payload)
    {
        var message = new WireMessage
        {
            Type = type,
            CorrelationId = correlationId,
            Payload = Serialize(payload)
        };

        var writer = new NetDataWriter();
        writer.Put(Serialize(message));
        peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private string Serialize<T>(T value)
    {
        return JsonSerializer.Serialize(value, serializerOptions);
    }

    private T Deserialize<T>(string json)
    {
        var value = JsonSerializer.Deserialize<T>(json, serializerOptions);
        return value ?? throw new InvalidOperationException($"Failed to deserialize '{typeof(T).Name}' payload.");
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
    }

    private sealed class WireMessage
    {
        public string Type { get; set; } = string.Empty;

        public string CorrelationId { get; set; } = string.Empty;

        public string Payload { get; set; } = string.Empty;
    }

    private sealed record JoinRequestDto(
        string JoinCode,
        string Username,
        SessionParticipantRole RequestedRole,
        Guid? ReconnectParticipantId);

    private sealed record JoinResponseDto(
        bool Accepted,
        string? RejectionReason,
        Guid? ParticipantId,
        HostSessionSnapshot? Snapshot,
        bool Reconnected);

    private sealed record EnvelopeRequestDto(SessionEnvelopeDto Envelope);

    private sealed record SnapshotRequestDto(string JoinCode, Guid ParticipantId);

    private sealed record SnapshotResponseDto(bool Succeeded, string? Message, HostSessionSnapshot? Snapshot);

    private sealed record DisconnectRequestDto(string JoinCode, Guid ParticipantId, string Reason);

    private sealed record ShutdownRequestDto(string JoinCode, string Reason);

    private sealed record CommandResultDto(bool Succeeded, string Message);

    private sealed class SessionEnvelopeDto
    {
        public Guid SessionId { get; set; }

        public string LobbyCode { get; set; } = string.Empty;

        public Guid ParticipantId { get; set; }

        public long SequenceNumber { get; set; }

        public DateTimeOffset SentAtUtc { get; set; }

        public SessionPayloadType PayloadType { get; set; }

        public string? Reason { get; set; }

        public string? MatchId { get; set; }

        public Guid? TeamId { get; set; }

        public int? Amount { get; set; }

        public long? InputSequence { get; set; }

        public float? MeleeMoveX { get; set; }

        public float? MeleeMoveY { get; set; }

        public float? RangedMoveX { get; set; }

        public float? RangedMoveY { get; set; }

        public IReadOnlyList<SessionEvolutionChoiceSnapshot>? EvolutionChoices { get; set; }

        public HostSessionSnapshot? Snapshot { get; set; }

        public SessionCombatStateSnapshot? CombatState { get; set; }
    }

    private sealed class Subscription : IDisposable
    {
        private readonly Action disposeAction;
        private bool isDisposed;

        public Subscription(Action disposeAction)
        {
            this.disposeAction = disposeAction ?? throw new ArgumentNullException(nameof(disposeAction));
        }

        public void Dispose()
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;
            disposeAction();
        }
    }
}
