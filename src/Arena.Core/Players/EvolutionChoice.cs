namespace Arena.Core.Players;

/// <summary>
/// Captures a player's post-round evolution decision.
/// </summary>
public sealed record EvolutionChoice
{
    /// <summary>
    /// Creates a new evolution choice.
    /// </summary>
    public EvolutionChoice(Guid playerId, string replacementAbilityId, StatBuffType buffType)
    {
        if (playerId == Guid.Empty)
        {
            throw new ArgumentException("Player id must be a non-empty GUID.", nameof(playerId));
        }

        if (string.IsNullOrWhiteSpace(replacementAbilityId))
        {
            throw new ArgumentException("Replacement ability is required.", nameof(replacementAbilityId));
        }

        PlayerId = playerId;
        ReplacementAbilityId = replacementAbilityId.Trim();
        BuffType = buffType;
    }

    /// <summary>
    /// Gets the player receiving the evolution update.
    /// </summary>
    public Guid PlayerId { get; }

    /// <summary>
    /// Gets the ability that replaces the player's current power.
    /// </summary>
    public string ReplacementAbilityId { get; }

    /// <summary>
    /// Gets the persistent buff awarded for the remainder of the tournament.
    /// </summary>
    public StatBuffType BuffType { get; }
}