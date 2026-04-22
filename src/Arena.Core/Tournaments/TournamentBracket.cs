using Arena.Core.Players;

namespace Arena.Core.Tournaments;

/// <summary>
/// Holds the teams, matches, and standings for one eight-team double-elimination tournament.
/// </summary>
public sealed class TournamentBracket
{
    private readonly List<Guid> eliminationOrder = [];
    private readonly Dictionary<string, BracketMatch> matches;
    private readonly Dictionary<Guid, TeamTournamentState> teamStates;
    private readonly Dictionary<Guid, Team> teams;

    internal TournamentBracket(
        Guid id,
        IDictionary<Guid, Team> teams,
        IDictionary<Guid, TeamTournamentState> teamStates,
        IDictionary<string, BracketMatch> matches)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Bracket id must be a non-empty GUID.", nameof(id));
        }

        ArgumentNullException.ThrowIfNull(teams);
        ArgumentNullException.ThrowIfNull(teamStates);
        ArgumentNullException.ThrowIfNull(matches);

        Id = id;
        this.teams = new Dictionary<Guid, Team>(teams);
        this.teamStates = new Dictionary<Guid, TeamTournamentState>(teamStates);
        this.matches = new Dictionary<string, BracketMatch>(matches, StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets the unique tournament bracket identifier.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the seeded teams participating in the tournament.
    /// </summary>
    public IReadOnlyDictionary<Guid, Team> Teams => teams;

    /// <summary>
    /// Gets the live per-team standing information.
    /// </summary>
    public IReadOnlyDictionary<Guid, TeamTournamentState> TeamStates => teamStates;

    /// <summary>
    /// Gets the fixed bracket matches keyed by match id.
    /// </summary>
    public IReadOnlyDictionary<string, BracketMatch> Matches => matches;

    /// <summary>
    /// Gets the order in which teams were knocked out of the bracket.
    /// </summary>
    public IReadOnlyList<Guid> EliminationOrder => eliminationOrder;

    /// <summary>
    /// Gets the champion team once the tournament is complete.
    /// </summary>
    public Guid? ChampionTeamId { get; internal set; }

    /// <summary>
    /// Gets the runner-up team once the tournament is complete.
    /// </summary>
    public Guid? RunnerUpTeamId { get; internal set; }

    /// <summary>
    /// Gets the third-place team once losers finals are complete.
    /// </summary>
    public Guid? ThirdPlaceTeamId { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the bracket has produced a champion.
    /// </summary>
    public bool IsCompleted => ChampionTeamId.HasValue;

    /// <summary>
    /// Gets the matches that are currently ready to be resolved.
    /// </summary>
    public IReadOnlyList<BracketMatch> ReadyMatches => matches.Values
        .Where(match => match.State == BracketMatchState.Ready)
        .OrderBy(match => match.Sequence)
        .ToArray();

    /// <summary>
    /// Resolves a match by id.
    /// </summary>
    public BracketMatch GetMatch(string matchId)
    {
        if (string.IsNullOrWhiteSpace(matchId))
        {
            throw new ArgumentException("Match id is required.", nameof(matchId));
        }

        if (!matches.TryGetValue(matchId.Trim(), out var match))
        {
            throw new KeyNotFoundException($"Match '{matchId}' was not found in the tournament bracket.");
        }

        return match;
    }

    /// <summary>
    /// Resolves the current state for one seeded team.
    /// </summary>
    public TeamTournamentState GetTeamState(Guid teamId)
    {
        if (!teamStates.TryGetValue(teamId, out var teamState))
        {
            throw new KeyNotFoundException($"Team '{teamId}' was not found in the tournament bracket.");
        }

        return teamState;
    }

    internal void RecordElimination(Guid teamId)
    {
        eliminationOrder.Add(teamId);
    }
}