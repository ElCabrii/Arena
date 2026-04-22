namespace Arena.Infrastructure.Multiplayer;

/// <summary>
/// Configures one LiteNetLib transport instance for host-authoritative multiplayer sessions.
/// </summary>
public sealed class LiteNetLibTransportOptions
{
    /// <summary>
    /// Gets or sets the mode used by this transport instance.
    /// </summary>
    public LiteNetLibTransportMode Mode { get; set; } = LiteNetLibTransportMode.Client;

    /// <summary>
    /// Gets or sets the connection key used by LiteNetLib handshake acceptance.
    /// </summary>
    public string ConnectionKey { get; set; } = "arena-phase4";

    /// <summary>
    /// Gets or sets the host address used by client mode.
    /// </summary>
    public string HostAddress { get; set; } = "127.0.0.1";

    /// <summary>
    /// Gets or sets the host UDP port used by client mode.
    /// </summary>
    public int HostPort { get; set; } = 18001;

    /// <summary>
    /// Gets or sets the listening UDP port used by host mode.
    /// </summary>
    public int ListenPort { get; set; } = 18001;

    /// <summary>
    /// Gets or sets the timeout for request/response exchanges.
    /// </summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets or sets the event poll interval.
    /// </summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(10);
}
