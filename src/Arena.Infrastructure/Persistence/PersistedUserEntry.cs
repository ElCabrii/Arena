namespace Arena.Infrastructure.Persistence;

/// <summary>
/// Represents one persisted user profile row.
/// </summary>
public sealed record PersistedUserEntry(
    Guid UserId,
    string Username,
    int TotalBettorScore,
    DateTimeOffset LastSeenAt);
