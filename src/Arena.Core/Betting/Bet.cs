namespace Arena.Core.Betting;

/// <summary>
/// Represents a spectator wager on a single round outcome.
/// </summary>
public sealed record Bet
{
    /// <summary>
    /// Creates a new bet.
    /// </summary>
    public Bet(Guid id, Guid spectatorId, string matchId, Guid predictedWinnerTeamId, int amount)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Bet id must be a non-empty GUID.", nameof(id));
        }

        if (spectatorId == Guid.Empty)
        {
            throw new ArgumentException("Spectator id must be a non-empty GUID.", nameof(spectatorId));
        }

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

        Id = id;
        SpectatorId = spectatorId;
        MatchId = matchId.Trim();
        PredictedWinnerTeamId = predictedWinnerTeamId;
        Amount = amount;
    }

    /// <summary>
    /// Gets the unique bet identifier.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the spectator who placed the wager.
    /// </summary>
    public Guid SpectatorId { get; }

    /// <summary>
    /// Gets the bracket match being wagered on.
    /// </summary>
    public string MatchId { get; }

    /// <summary>
    /// Gets the team predicted to win the round.
    /// </summary>
    public Guid PredictedWinnerTeamId { get; }

    /// <summary>
    /// Gets the number of virtual points risked on the outcome.
    /// </summary>
    public int Amount { get; }
}