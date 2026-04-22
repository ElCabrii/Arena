namespace Arena.Core.Tournaments;

/// <summary>
/// Tracks a team's seed, loss count, and final standing as the bracket advances.
/// </summary>
public sealed class TeamTournamentState
{
    /// <summary>
    /// Creates a new team tournament state.
    /// </summary>
    public TeamTournamentState(Guid teamId, int seed)
    {
        if (teamId == Guid.Empty)
        {
            throw new ArgumentException("Team id must be a non-empty GUID.", nameof(teamId));
        }

        if (seed <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seed), "Seed must be greater than zero.");
        }

        TeamId = teamId;
        Seed = seed;
        Status = TeamTournamentStatus.Active;
    }

    /// <summary>
    /// Gets the team tracked by the state object.
    /// </summary>
    public Guid TeamId { get; }

    /// <summary>
    /// Gets the original seed used when creating the bracket.
    /// </summary>
    public int Seed { get; }

    /// <summary>
    /// Gets the number of losses recorded for the team.
    /// </summary>
    public int LossCount { get; private set; }

    /// <summary>
    /// Gets the team's current tournament status.
    /// </summary>
    public TeamTournamentStatus Status { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the team can still advance in the bracket.
    /// </summary>
    public bool IsActive => Status == TeamTournamentStatus.Active;

    internal void RecordLoss()
    {
        if (!IsActive)
        {
            throw new InvalidOperationException($"Team '{TeamId}' is no longer active in the tournament.");
        }

        LossCount++;
    }

    internal void MarkChampion()
    {
        EnsureActive();
        Status = TeamTournamentStatus.Champion;
    }

    internal void MarkRunnerUp()
    {
        EnsureActive();
        Status = TeamTournamentStatus.RunnerUp;
    }

    internal void MarkThirdPlace()
    {
        EnsureActive();
        Status = TeamTournamentStatus.ThirdPlace;
    }

    internal void MarkEliminated()
    {
        EnsureActive();
        Status = TeamTournamentStatus.Eliminated;
    }

    private void EnsureActive()
    {
        if (!IsActive)
        {
            throw new InvalidOperationException($"Team '{TeamId}' is no longer active in the tournament.");
        }
    }
}