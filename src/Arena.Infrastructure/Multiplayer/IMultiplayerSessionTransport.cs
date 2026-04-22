namespace Arena.Infrastructure.Multiplayer;

/// <summary>
/// Defines the transport boundary used by host and client multiplayer session services.
/// </summary>
public interface IMultiplayerSessionTransport
{
    /// <summary>
    /// Registers a host session so clients can resolve it by join code.
    /// </summary>
    void RegisterHost(MultiplayerHostSessionCoordinator hostSession);

    /// <summary>
    /// Attempts to join a host session.
    /// </summary>
    SessionJoinResponse Join(SessionJoinRequest request);

    /// <summary>
    /// Sends one command envelope from a client to the host.
    /// </summary>
    SessionCommandResult SendEnvelope(SessionEnvelope envelope);

    /// <summary>
    /// Resolves the current host snapshot for a participant.
    /// </summary>
    HostSessionSnapshot GetSnapshot(string joinCode, Guid participantId);

    /// <summary>
    /// Disconnects a participant from an active host session.
    /// </summary>
    SessionCommandResult Disconnect(string joinCode, Guid participantId, string reason);

    /// <summary>
    /// Shuts down an active host session.
    /// </summary>
    SessionCommandResult ShutdownHost(string joinCode, string reason);

    /// <summary>
    /// Subscribes to envelopes addressed to a participant.
    /// </summary>
    IDisposable Subscribe(Guid participantId, Action<SessionEnvelope> onEnvelope);
}