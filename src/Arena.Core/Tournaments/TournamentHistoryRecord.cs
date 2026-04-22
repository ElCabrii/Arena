using Arena.Core.Betting;

namespace Arena.Core.Tournaments;

/// <summary>
/// Captures the summary data needed to render a completed tournament in history views.
/// </summary>
public sealed record TournamentHistoryRecord
{
    /// <summary>
    /// Creates a new tournament history record.
    /// </summary>
    public TournamentHistoryRecord(
        Guid tournamentId,
        DateTimeOffset completedAt,
        IReadOnlyList<Guid> teamPlacements,
        IReadOnlyList<SpectatorLeaderboardEntry> bettorPlacements)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament id must be a non-empty GUID.", nameof(tournamentId));
        }

        ArgumentNullException.ThrowIfNull(teamPlacements);
        ArgumentNullException.ThrowIfNull(bettorPlacements);

        if (teamPlacements.Count == 0)
        {
            throw new ArgumentException("At least one team placement is required.", nameof(teamPlacements));
        }

        TournamentId = tournamentId;
        CompletedAt = completedAt;
        TeamPlacements = teamPlacements.ToArray();
        BettorPlacements = bettorPlacements.ToArray();
    }

    /// <summary>
    /// Gets the completed tournament identifier.
    /// </summary>
    public Guid TournamentId { get; }

    /// <summary>
    /// Gets when the tournament was completed.
    /// </summary>
    public DateTimeOffset CompletedAt { get; }

    /// <summary>
    /// Gets team placements with champion first.
    /// </summary>
    public IReadOnlyList<Guid> TeamPlacements { get; }

    /// <summary>
    /// Gets the spectator leaderboard captured for history views.
    /// </summary>
    public IReadOnlyList<SpectatorLeaderboardEntry> BettorPlacements { get; }
}