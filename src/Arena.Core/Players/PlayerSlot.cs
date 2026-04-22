namespace Arena.Core.Players;

/// <summary>
/// Tracks a player's fixed role and evolving combat build inside a tournament.
/// </summary>
public sealed class PlayerSlot
{
    private readonly List<StatBuffType> buffs = [];

    /// <summary>
    /// Creates a new player slot.
    /// </summary>
    public PlayerSlot(UserProfile profile, RoleType role, string currentAbilityId)
    {
        ArgumentNullException.ThrowIfNull(profile);

        if (string.IsNullOrWhiteSpace(currentAbilityId))
        {
            throw new ArgumentException("Current ability is required.", nameof(currentAbilityId));
        }

        Profile = profile;
        Role = role;
        CurrentAbilityId = currentAbilityId.Trim();
    }

    /// <summary>
    /// Gets the user id for the player occupying the slot.
    /// </summary>
    public Guid PlayerId => Profile.Id;

    /// <summary>
    /// Gets the user profile associated with the slot.
    /// </summary>
    public UserProfile Profile { get; }

    /// <summary>
    /// Gets the fixed combat role for the slot.
    /// </summary>
    public RoleType Role { get; }

    /// <summary>
    /// Gets the ability currently equipped for the next round.
    /// </summary>
    public string CurrentAbilityId { get; private set; }

    /// <summary>
    /// Gets the persistent buffs accumulated across the tournament.
    /// </summary>
    public IReadOnlyList<StatBuffType> Buffs => buffs;

    /// <summary>
    /// Applies a single evolution choice after a completed round.
    /// </summary>
    public void ApplyEvolution(EvolutionChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);

        if (choice.PlayerId != PlayerId)
        {
            throw new ArgumentException("The evolution choice does not belong to this player.", nameof(choice));
        }

        if (string.Equals(CurrentAbilityId, choice.ReplacementAbilityId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Evolution must replace the current ability with a different one.");
        }

        CurrentAbilityId = choice.ReplacementAbilityId;
        buffs.Add(choice.BuffType);
    }
}