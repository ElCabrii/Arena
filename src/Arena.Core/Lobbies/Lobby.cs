using Arena.Core.Players;

namespace Arena.Core.Lobbies;

/// <summary>
/// Represents a host-created room that gathers teams and spectators before the tournament starts.
/// </summary>
public sealed class Lobby
{
    private readonly List<UserProfile> spectators = [];
    private readonly List<Team> teams = [];

    /// <summary>
    /// Creates a new lobby.
    /// </summary>
    public Lobby(Guid id, string joinCode, UserProfile host)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Lobby id must be a non-empty GUID.", nameof(id));
        }

        ArgumentNullException.ThrowIfNull(host);

        Id = id;
        JoinCode = ValidateJoinCode(joinCode);
        Host = host;
    }

    /// <summary>
    /// Gets the unique lobby identifier.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the four-digit code used by joining users.
    /// </summary>
    public string JoinCode { get; }

    /// <summary>
    /// Gets the authoritative host profile for the lobby.
    /// </summary>
    public UserProfile Host { get; }

    /// <summary>
    /// Gets the teams currently registered in the room.
    /// </summary>
    public IReadOnlyList<Team> Teams => teams;

    /// <summary>
    /// Gets the spectators currently observing the lobby.
    /// </summary>
    public IReadOnlyList<UserProfile> Spectators => spectators;

    /// <summary>
    /// Gets a value indicating whether the lobby has enough teams to start a tournament.
    /// </summary>
    public bool CanStartTournament => teams.Count == 8;

    /// <summary>
    /// Adds a team to the lobby before bracket generation.
    /// </summary>
    public void AddTeam(Team team)
    {
        ArgumentNullException.ThrowIfNull(team);

        if (teams.Count >= 8)
        {
            throw new InvalidOperationException("The lobby already contains the maximum number of teams.");
        }

        if (teams.Any(existing => existing.Id == team.Id))
        {
            throw new InvalidOperationException("The team has already joined this lobby.");
        }

        teams.Add(team);
    }

    /// <summary>
    /// Adds a spectator to the lobby.
    /// </summary>
    public void AddSpectator(UserProfile spectator)
    {
        ArgumentNullException.ThrowIfNull(spectator);

        if (spectators.Any(existing => existing.Id == spectator.Id))
        {
            throw new InvalidOperationException("The spectator has already joined this lobby.");
        }

        spectators.Add(spectator);
    }

    private static string ValidateJoinCode(string joinCode)
    {
        if (string.IsNullOrWhiteSpace(joinCode))
        {
            throw new ArgumentException("Join code is required.", nameof(joinCode));
        }

        var trimmedCode = joinCode.Trim();
        if (trimmedCode.Length != 4 || !trimmedCode.All(char.IsDigit))
        {
            throw new ArgumentException("Join code must be a four-digit value.", nameof(joinCode));
        }

        return trimmedCode;
    }
}