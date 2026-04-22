namespace Arena.Core.Players;

/// <summary>
/// Represents a user identity shared across lobbies, tournaments, and spectator leaderboards.
/// </summary>
public sealed record UserProfile
{
    /// <summary>
    /// Creates a new user profile.
    /// </summary>
    public UserProfile(Guid id, string username, int totalBettorScore = 0)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("User id must be a non-empty GUID.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(username))
        {
            throw new ArgumentException("Username is required.", nameof(username));
        }

        if (totalBettorScore < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(totalBettorScore), "Bettor score cannot be negative.");
        }

        Id = id;
        Username = username.Trim();
        TotalBettorScore = totalBettorScore;
    }

    /// <summary>
    /// Gets the unique user identifier.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the display name shown in lobbies and tournament UI.
    /// </summary>
    public string Username { get; }

    /// <summary>
    /// Gets the cumulative bettor score stored between tournaments.
    /// </summary>
    public int TotalBettorScore { get; }
}