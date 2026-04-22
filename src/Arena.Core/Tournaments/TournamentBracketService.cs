using Arena.Core.Players;

namespace Arena.Core.Tournaments;

/// <summary>
/// Creates and advances the fixed eight-team double-elimination tournament bracket.
/// </summary>
public sealed class TournamentBracketService
{
    private const string GrandFinalId = "GF";
    private const string LosersFinalId = "L6";

    private static readonly MatchDefinition[] MatchDefinitions =
    [
        new("W1", BracketSide.Winners, 1, 1),
        new("W2", BracketSide.Winners, 1, 2),
        new("W3", BracketSide.Winners, 1, 3),
        new("W4", BracketSide.Winners, 1, 4),
        new("W5", BracketSide.Winners, 2, 5),
        new("W6", BracketSide.Winners, 2, 6),
        new("L1", BracketSide.Losers, 1, 7),
        new("L2", BracketSide.Losers, 1, 8),
        new("W7", BracketSide.Winners, 3, 9),
        new("L3", BracketSide.Losers, 2, 10),
        new("L4", BracketSide.Losers, 2, 11),
        new("L5", BracketSide.Losers, 3, 12),
        new("L6", BracketSide.Losers, 4, 13),
        new("GF", BracketSide.GrandFinal, 1, 14)
    ];

    private static readonly IReadOnlyDictionary<string, MatchRoute> Routes =
        new Dictionary<string, MatchRoute>(StringComparer.Ordinal)
        {
            ["W1"] = new MatchRoute(new RouteTarget("W5", BracketMatch.BracketSlot.TeamA), new RouteTarget("L1", BracketMatch.BracketSlot.TeamA)),
            ["W2"] = new MatchRoute(new RouteTarget("W5", BracketMatch.BracketSlot.TeamB), new RouteTarget("L1", BracketMatch.BracketSlot.TeamB)),
            ["W3"] = new MatchRoute(new RouteTarget("W6", BracketMatch.BracketSlot.TeamA), new RouteTarget("L2", BracketMatch.BracketSlot.TeamA)),
            ["W4"] = new MatchRoute(new RouteTarget("W6", BracketMatch.BracketSlot.TeamB), new RouteTarget("L2", BracketMatch.BracketSlot.TeamB)),
            ["W5"] = new MatchRoute(new RouteTarget("W7", BracketMatch.BracketSlot.TeamA), new RouteTarget("L4", BracketMatch.BracketSlot.TeamB)),
            ["W6"] = new MatchRoute(new RouteTarget("W7", BracketMatch.BracketSlot.TeamB), new RouteTarget("L3", BracketMatch.BracketSlot.TeamB)),
            ["L1"] = new MatchRoute(new RouteTarget("L3", BracketMatch.BracketSlot.TeamA), null),
            ["L2"] = new MatchRoute(new RouteTarget("L4", BracketMatch.BracketSlot.TeamA), null),
            ["W7"] = new MatchRoute(new RouteTarget("GF", BracketMatch.BracketSlot.TeamA), new RouteTarget("L6", BracketMatch.BracketSlot.TeamB)),
            ["L3"] = new MatchRoute(new RouteTarget("L5", BracketMatch.BracketSlot.TeamA), null),
            ["L4"] = new MatchRoute(new RouteTarget("L5", BracketMatch.BracketSlot.TeamB), null),
            ["L5"] = new MatchRoute(new RouteTarget("L6", BracketMatch.BracketSlot.TeamA), null),
            ["L6"] = new MatchRoute(new RouteTarget("GF", BracketMatch.BracketSlot.TeamB), null),
            ["GF"] = new MatchRoute(null, null)
        };

    /// <summary>
    /// Creates the fixed double-elimination bracket from teams provided in seed order.
    /// </summary>
    public TournamentBracket CreateBracket(IReadOnlyList<Team> seededTeams)
    {
        ArgumentNullException.ThrowIfNull(seededTeams);

        if (seededTeams.Count != 8)
        {
            throw new ArgumentException("Exactly eight teams are required to seed the bracket.", nameof(seededTeams));
        }

        if (seededTeams.Select(team => team.Id).Distinct().Count() != seededTeams.Count)
        {
            throw new ArgumentException("Seeded teams must be unique.", nameof(seededTeams));
        }

        var teams = seededTeams.ToDictionary(team => team.Id);
        var teamStates = seededTeams
            .Select((team, index) => new TeamTournamentState(team.Id, index + 1))
            .ToDictionary(state => state.TeamId);

        var matches = MatchDefinitions.ToDictionary(
            definition => definition.Id,
            definition => new BracketMatch(definition.Id, definition.Side, definition.Round, definition.Sequence),
            StringComparer.Ordinal);

        SeedOpeningMatches(matches, seededTeams);

        return new TournamentBracket(Guid.NewGuid(), teams, teamStates, matches);
    }

    /// <summary>
    /// Records a completed match and advances teams through the fixed bracket graph.
    /// </summary>
    public RoundResult RecordMatchResult(
        TournamentBracket bracket,
        string matchId,
        Guid winnerTeamId,
        DateTimeOffset? completedAt = null)
    {
        ArgumentNullException.ThrowIfNull(bracket);

        if (string.IsNullOrWhiteSpace(matchId))
        {
            throw new ArgumentException("Match id is required.", nameof(matchId));
        }

        if (winnerTeamId == Guid.Empty)
        {
            throw new ArgumentException("Winner team id must be a non-empty GUID.", nameof(winnerTeamId));
        }

        var match = bracket.GetMatch(matchId.Trim());
        if (match.State != BracketMatchState.Ready)
        {
            throw new InvalidOperationException($"Match '{match.Id}' is not ready to be resolved.");
        }

        if (!match.HasParticipant(winnerTeamId))
        {
            throw new InvalidOperationException($"Team '{winnerTeamId}' is not participating in match '{match.Id}'.");
        }

        var loserTeamId = match.GetOpponent(winnerTeamId);
        var result = new RoundResult(match.Id, winnerTeamId, loserTeamId, completedAt ?? DateTimeOffset.UtcNow);
        match.RecordResult(result);

        var loserState = bracket.GetTeamState(loserTeamId);
        loserState.RecordLoss();

        var route = Routes[match.Id];
        RouteTeam(bracket, winnerTeamId, route.WinnerTarget);
        HandleLoser(bracket, match.Id, loserTeamId, route.LoserTarget);

        if (string.Equals(match.Id, GrandFinalId, StringComparison.Ordinal))
        {
            bracket.ChampionTeamId = winnerTeamId;
            bracket.RunnerUpTeamId = loserTeamId;
            bracket.GetTeamState(winnerTeamId).MarkChampion();
            bracket.GetTeamState(loserTeamId).MarkRunnerUp();
        }

        return result;
    }

    private static void HandleLoser(TournamentBracket bracket, string matchId, Guid loserTeamId, RouteTarget? target)
    {
        if (target is not null)
        {
            RouteTeam(bracket, loserTeamId, target);
            return;
        }

        if (string.Equals(matchId, GrandFinalId, StringComparison.Ordinal))
        {
            return;
        }

        var loserState = bracket.GetTeamState(loserTeamId);
        if (string.Equals(matchId, LosersFinalId, StringComparison.Ordinal))
        {
            bracket.ThirdPlaceTeamId = loserTeamId;
            loserState.MarkThirdPlace();
        }
        else
        {
            loserState.MarkEliminated();
        }

        bracket.RecordElimination(loserTeamId);
    }

    private static void RouteTeam(TournamentBracket bracket, Guid teamId, RouteTarget? target)
    {
        if (target is null)
        {
            return;
        }

        bracket.GetMatch(target.MatchId).AssignParticipant(target.Slot, teamId);
    }

    private static void SeedOpeningMatches(IDictionary<string, BracketMatch> matches, IReadOnlyList<Team> seededTeams)
    {
        matches["W1"].AssignParticipant(BracketMatch.BracketSlot.TeamA, seededTeams[0].Id);
        matches["W1"].AssignParticipant(BracketMatch.BracketSlot.TeamB, seededTeams[7].Id);
        matches["W2"].AssignParticipant(BracketMatch.BracketSlot.TeamA, seededTeams[3].Id);
        matches["W2"].AssignParticipant(BracketMatch.BracketSlot.TeamB, seededTeams[4].Id);
        matches["W3"].AssignParticipant(BracketMatch.BracketSlot.TeamA, seededTeams[1].Id);
        matches["W3"].AssignParticipant(BracketMatch.BracketSlot.TeamB, seededTeams[6].Id);
        matches["W4"].AssignParticipant(BracketMatch.BracketSlot.TeamA, seededTeams[2].Id);
        matches["W4"].AssignParticipant(BracketMatch.BracketSlot.TeamB, seededTeams[5].Id);
    }

    private sealed record MatchDefinition(string Id, BracketSide Side, int Round, int Sequence);

    private sealed record MatchRoute(RouteTarget? WinnerTarget, RouteTarget? LoserTarget);

    private sealed record RouteTarget(string MatchId, BracketMatch.BracketSlot Slot);
}