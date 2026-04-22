namespace Arena.Core.Tournaments;

/// <summary>
/// Represents one scheduled matchup inside the fixed double-elimination bracket.
/// </summary>
public sealed class BracketMatch
{
    /// <summary>
    /// Creates a new bracket match.
    /// </summary>
    public BracketMatch(string id, BracketSide side, int round, int sequence)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Match id is required.", nameof(id));
        }

        if (round <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(round), "Round must be greater than zero.");
        }

        if (sequence <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sequence), "Sequence must be greater than zero.");
        }

        Id = id.Trim();
        Side = side;
        Round = round;
        Sequence = sequence;
    }

    /// <summary>
    /// Gets the match identifier.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets which part of the bracket the match belongs to.
    /// </summary>
    public BracketSide Side { get; }

    /// <summary>
    /// Gets the round number within the bracket side.
    /// </summary>
    public int Round { get; }

    /// <summary>
    /// Gets the stable presentation order for the match.
    /// </summary>
    public int Sequence { get; }

    /// <summary>
    /// Gets the team assigned to the first slot.
    /// </summary>
    public Guid? TeamAId { get; private set; }

    /// <summary>
    /// Gets the team assigned to the second slot.
    /// </summary>
    public Guid? TeamBId { get; private set; }

    /// <summary>
    /// Gets the resolved result once the match is complete.
    /// </summary>
    public RoundResult? Result { get; private set; }

    /// <summary>
    /// Gets the current readiness state for the match.
    /// </summary>
    public BracketMatchState State => Result is not null
        ? BracketMatchState.Completed
        : TeamAId.HasValue && TeamBId.HasValue
            ? BracketMatchState.Ready
            : BracketMatchState.WaitingForParticipants;

    /// <summary>
    /// Checks whether a team is assigned to either slot.
    /// </summary>
    public bool HasParticipant(Guid teamId)
    {
        return teamId != Guid.Empty && (TeamAId == teamId || TeamBId == teamId);
    }

    internal void AssignParticipant(BracketSlot slot, Guid teamId)
    {
        if (teamId == Guid.Empty)
        {
            throw new ArgumentException("Team id must be a non-empty GUID.", nameof(teamId));
        }

        if (Result is not null)
        {
            throw new InvalidOperationException($"Match '{Id}' has already been completed.");
        }

        if (slot == BracketSlot.TeamA)
        {
            if (TeamAId.HasValue && TeamAId.Value != teamId)
            {
                throw new InvalidOperationException($"Match '{Id}' already has a different team in slot A.");
            }

            if (TeamBId == teamId)
            {
                throw new InvalidOperationException($"Match '{Id}' cannot contain the same team in both slots.");
            }

            TeamAId = teamId;
            return;
        }

        if (TeamBId.HasValue && TeamBId.Value != teamId)
        {
            throw new InvalidOperationException($"Match '{Id}' already has a different team in slot B.");
        }

        if (TeamAId == teamId)
        {
            throw new InvalidOperationException($"Match '{Id}' cannot contain the same team in both slots.");
        }

        TeamBId = teamId;
    }

    internal Guid GetOpponent(Guid teamId)
    {
        if (!TeamAId.HasValue || !TeamBId.HasValue)
        {
            throw new InvalidOperationException($"Match '{Id}' does not have two participants yet.");
        }

        if (TeamAId == teamId)
        {
            return TeamBId.Value;
        }

        if (TeamBId == teamId)
        {
            return TeamAId.Value;
        }

        throw new InvalidOperationException($"Team '{teamId}' is not participating in match '{Id}'.");
    }

    internal void RecordResult(RoundResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (!string.Equals(Id, result.MatchId, StringComparison.Ordinal))
        {
            throw new ArgumentException("Round result does not belong to this match.", nameof(result));
        }

        if (State != BracketMatchState.Ready)
        {
            throw new InvalidOperationException($"Match '{Id}' is not ready to record a result.");
        }

        if (!HasParticipant(result.WinnerTeamId) || !HasParticipant(result.LoserTeamId))
        {
            throw new InvalidOperationException($"Round result does not match the assigned participants for '{Id}'.");
        }

        Result = result;
    }

    internal enum BracketSlot
    {
        TeamA = 0,
        TeamB = 1
    }
}