namespace Arena.Core.Tournaments;

/// <summary>
/// Represents the authoritative outcome of a single bracket combat round.
/// </summary>
public sealed record RoundResult
{
    /// <summary>
    /// Creates a new round result.
    /// </summary>
    public RoundResult(string matchId, Guid winnerTeamId, Guid loserTeamId, DateTimeOffset completedAt)
    {
        if (string.IsNullOrWhiteSpace(matchId))
        {
            throw new ArgumentException("Match id is required.", nameof(matchId));
        }

        if (winnerTeamId == Guid.Empty)
        {
            throw new ArgumentException("Winner team id must be a non-empty GUID.", nameof(winnerTeamId));
        }

        if (loserTeamId == Guid.Empty)
        {
            throw new ArgumentException("Loser team id must be a non-empty GUID.", nameof(loserTeamId));
        }

        if (winnerTeamId == loserTeamId)
        {
            throw new ArgumentException("Winner and loser cannot be the same team.");
        }

        MatchId = matchId.Trim();
        WinnerTeamId = winnerTeamId;
        LoserTeamId = loserTeamId;
        CompletedAt = completedAt;
    }

    /// <summary>
    /// Gets the resolved match identifier.
    /// </summary>
    public string MatchId { get; }

    /// <summary>
    /// Gets the team that advanced from the round.
    /// </summary>
    public Guid WinnerTeamId { get; }

    /// <summary>
    /// Gets the team that took the loss for the round.
    /// </summary>
    public Guid LoserTeamId { get; }

    /// <summary>
    /// Gets the timestamp assigned to the authoritative result.
    /// </summary>
    public DateTimeOffset CompletedAt { get; }
}