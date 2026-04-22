using Arena.Core.Players;
using Arena.Core.Tournaments;

namespace Arena.App.Services;

public sealed class MockRoundResolutionService
{
    public Guid ResolveWinner(TournamentBracket bracket, BracketMatch match)
    {
        ArgumentNullException.ThrowIfNull(bracket);
        ArgumentNullException.ThrowIfNull(match);

        if (match.State != BracketMatchState.Ready || !match.TeamAId.HasValue || !match.TeamBId.HasValue)
        {
            throw new InvalidOperationException("The selected match is not ready for mock resolution.");
        }

        var teamA = bracket.Teams[match.TeamAId.Value];
        var teamB = bracket.Teams[match.TeamBId.Value];
        var teamAState = bracket.GetTeamState(teamA.Id);
        var teamBState = bracket.GetTeamState(teamB.Id);
        var teamAScore = CalculateTeamScore(teamA, teamAState, match);
        var teamBScore = CalculateTeamScore(teamB, teamBState, match);

        if (teamAScore == teamBScore)
        {
            return teamAState.Seed <= teamBState.Seed ? teamA.Id : teamB.Id;
        }

        return teamAScore > teamBScore ? teamA.Id : teamB.Id;
    }

    private static int CalculateTeamScore(Team team, TeamTournamentState state, BracketMatch match)
    {
        var progressionScore = team.Players.Sum(player => player.Buffs.Count * 6 + player.CurrentAbilityId.Sum(character => character) % 9);
        var resilienceScore = (9 - state.Seed) * 5 - state.LossCount * 4;
        var stageScore = match.Side switch
        {
            BracketSide.Winners => 3,
            BracketSide.Losers => 1,
            _ => 5
        };

        return 100 + progressionScore + resilienceScore + stageScore + match.Round * 2;
    }
}