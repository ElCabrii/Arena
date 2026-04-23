namespace Arena.Infrastructure.Multiplayer;

/// <summary>
/// In-memory transport used to validate host-authoritative flow before wiring a real network transport.
/// </summary>
public sealed class InMemoryMultiplayerSessionTransport : IMultiplayerSessionTransport
{
    private readonly object gate = new();
    private readonly Dictionary<string, MultiplayerHostSessionCoordinator> hosts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HostEventSubscription> hostSubscriptions = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, List<Action<SessionEnvelope>>> participantSubscribers = [];

    /// <summary>
    /// Disconnects a participant from an active host session.
    /// </summary>
    public SessionCommandResult Disconnect(string joinCode, Guid participantId, string reason)
    {
        if (participantId == Guid.Empty)
        {
            throw new ArgumentException("Participant id must be a non-empty GUID.", nameof(participantId));
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Disconnect reason is required.", nameof(reason));
        }

        var host = ResolveHostByJoinCode(joinCode);
        return host is null
            ? SessionCommandResult.Failed("The entered join code is invalid.")
            : host.DisconnectParticipant(participantId, reason.Trim());
    }

    /// <summary>
    /// Resolves the current host snapshot for a participant.
    /// </summary>
    public HostSessionSnapshot GetSnapshot(string joinCode, Guid participantId)
    {
        if (participantId == Guid.Empty)
        {
            throw new ArgumentException("Participant id must be a non-empty GUID.", nameof(participantId));
        }

        var host = ResolveHostByJoinCode(joinCode) ?? throw new InvalidOperationException("The entered join code is invalid.");
        return host.GetSnapshot(participantId);
    }

    /// <summary>
    /// Attempts to join a host session.
    /// </summary>
    public SessionJoinResponse Join(SessionJoinRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var host = ResolveHostByJoinCode(request.JoinCode);
        if (host is null)
        {
            return SessionJoinResponse.Rejected("The entered join code is invalid.");
        }

        var response = host.JoinParticipant(request);
        if (response.Accepted && response.ParticipantId.HasValue)
        {
            lock (gate)
            {
                participantSubscribers.TryAdd(response.ParticipantId.Value, []);
            }
        }

        return response;
    }

    /// <summary>
    /// Registers a host session so clients can resolve it by join code.
    /// </summary>
    public void RegisterHost(MultiplayerHostSessionCoordinator hostSession)
    {
        ArgumentNullException.ThrowIfNull(hostSession);

        EventHandler<HostSessionSnapshot> snapshotHandler = (_, snapshot) =>
        {
            var envelope = hostSession.CreateServerEnvelope(new SnapshotEventPayload(snapshot));
            var participantIds = snapshot.Participants.Select(participant => participant.ParticipantId).ToArray();
            DispatchToParticipants(participantIds, envelope);

            if (snapshot.CombatState is not null)
            {
                var combatEnvelope = hostSession.CreateServerEnvelope(new CombatSnapshotEventPayload(snapshot.CombatState));
                DispatchToParticipants(participantIds, combatEnvelope);
            }
        };

        EventHandler<string> closedHandler = (_, reason) =>
        {
            var envelope = hostSession.CreateServerEnvelope(new SessionClosedEventPayload(reason));
            DispatchToParticipants(hostSession.GetKnownParticipantIds(), envelope);
            RemoveHostRegistration(hostSession.JoinCode);
        };

        lock (gate)
        {
            if (hosts.ContainsKey(hostSession.JoinCode))
            {
                throw new InvalidOperationException($"A host session is already registered for join code '{hostSession.JoinCode}'.");
            }

            hosts.Add(hostSession.JoinCode, hostSession);
            hostSubscriptions.Add(hostSession.JoinCode, new HostEventSubscription(snapshotHandler, closedHandler));
            participantSubscribers.TryAdd(hostSession.HostParticipantId, []);
        }

        hostSession.SnapshotUpdated += snapshotHandler;
        hostSession.SessionClosed += closedHandler;
    }

    /// <summary>
    /// Sends one command envelope from a client to the host.
    /// </summary>
    public SessionCommandResult SendEnvelope(SessionEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        var host = ResolveHostByJoinCode(envelope.LobbyCode);
        return host is null
            ? SessionCommandResult.Failed("The entered join code is invalid.")
            : host.HandleEnvelope(envelope);
    }

    /// <summary>
    /// Shuts down an active host session.
    /// </summary>
    public SessionCommandResult ShutdownHost(string joinCode, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Shutdown reason is required.", nameof(reason));
        }

        var host = ResolveHostByJoinCode(joinCode);
        return host is null
            ? SessionCommandResult.Failed("The entered join code is invalid.")
            : host.Shutdown(reason.Trim());
    }

    /// <summary>
    /// Subscribes to envelopes addressed to a participant.
    /// </summary>
    public IDisposable Subscribe(Guid participantId, Action<SessionEnvelope> onEnvelope)
    {
        if (participantId == Guid.Empty)
        {
            throw new ArgumentException("Participant id must be a non-empty GUID.", nameof(participantId));
        }

        ArgumentNullException.ThrowIfNull(onEnvelope);

        lock (gate)
        {
            if (!participantSubscribers.TryGetValue(participantId, out var handlers))
            {
                handlers = [];
                participantSubscribers.Add(participantId, handlers);
            }

            handlers.Add(onEnvelope);
        }

        return new Subscription(() => RemoveSubscriber(participantId, onEnvelope));
    }

    private void DispatchToParticipants(IEnumerable<Guid> participantIds, SessionEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(participantIds);
        ArgumentNullException.ThrowIfNull(envelope);

        var callbackTargets = new List<Action<SessionEnvelope>>();

        lock (gate)
        {
            foreach (var participantId in participantIds.Distinct())
            {
                if (!participantSubscribers.TryGetValue(participantId, out var subscribers))
                {
                    continue;
                }

                callbackTargets.AddRange(subscribers);
            }
        }

        foreach (var callback in callbackTargets)
        {
            callback(envelope);
        }
    }

    private void RemoveHostRegistration(string joinCode)
    {
        if (string.IsNullOrWhiteSpace(joinCode))
        {
            return;
        }

        MultiplayerHostSessionCoordinator? hostSession;
        HostEventSubscription? subscription;

        lock (gate)
        {
            if (!hosts.TryGetValue(joinCode, out hostSession))
            {
                return;
            }

            hosts.Remove(joinCode);
            hostSubscriptions.TryGetValue(joinCode, out subscription);
            hostSubscriptions.Remove(joinCode);
        }

        if (subscription is not null)
        {
            hostSession.SnapshotUpdated -= subscription.SnapshotUpdated;
            hostSession.SessionClosed -= subscription.SessionClosed;
        }

        var participantIds = hostSession.GetKnownParticipantIds();
        lock (gate)
        {
            foreach (var participantId in participantIds)
            {
                participantSubscribers.Remove(participantId);
            }
        }
    }

    private void RemoveSubscriber(Guid participantId, Action<SessionEnvelope> callback)
    {
        lock (gate)
        {
            if (!participantSubscribers.TryGetValue(participantId, out var handlers))
            {
                return;
            }

            handlers.Remove(callback);
            if (handlers.Count == 0)
            {
                participantSubscribers.Remove(participantId);
            }
        }
    }

    private MultiplayerHostSessionCoordinator? ResolveHostByJoinCode(string joinCode)
    {
        if (string.IsNullOrWhiteSpace(joinCode))
        {
            return null;
        }

        var trimmedJoinCode = joinCode.Trim();
        lock (gate)
        {
            hosts.TryGetValue(trimmedJoinCode, out var host);
            return host;
        }
    }

    private sealed record HostEventSubscription(
        EventHandler<HostSessionSnapshot> SnapshotUpdated,
        EventHandler<string> SessionClosed);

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