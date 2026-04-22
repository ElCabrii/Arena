namespace Arena.Core.Players;

/// <summary>
/// Represents a tournament team with the required melee and ranged composition.
/// </summary>
public sealed class Team
{
    private readonly List<PlayerSlot> players;

    /// <summary>
    /// Creates a new team.
    /// </summary>
    public Team(Guid id, string name, IEnumerable<PlayerSlot> players)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Team id must be a non-empty GUID.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Team name is required.", nameof(name));
        }

        ArgumentNullException.ThrowIfNull(players);

        var playerList = players.ToList();
        if (playerList.Count != 2)
        {
            throw new ArgumentException("Teams must contain exactly two players.", nameof(players));
        }

        if (playerList.Select(player => player.PlayerId).Distinct().Count() != 2)
        {
            throw new ArgumentException("Teams cannot contain duplicate players.", nameof(players));
        }

        if (playerList.Count(player => player.Role == RoleType.Melee) != 1 ||
            playerList.Count(player => player.Role == RoleType.Ranged) != 1)
        {
            throw new ArgumentException("Teams must contain exactly one melee player and one ranged player.", nameof(players));
        }

        Id = id;
        Name = name.Trim();
        this.players = playerList;
    }

    /// <summary>
    /// Gets the unique team identifier.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the display name for the team.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the two player slots that make up the team.
    /// </summary>
    public IReadOnlyList<PlayerSlot> Players => players;

    /// <summary>
    /// Resolves one player from the team by profile id.
    /// </summary>
    public PlayerSlot GetPlayer(Guid playerId)
    {
        var player = players.SingleOrDefault(slot => slot.PlayerId == playerId);
        return player ?? throw new KeyNotFoundException($"Player '{playerId}' was not found in team '{Name}'.");
    }
}