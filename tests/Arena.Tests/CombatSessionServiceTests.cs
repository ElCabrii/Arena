using Arena.App.Services;
using Arena.Combat;
using Arena.Core.Evolution;
using Arena.Core.Players;
using Arena.Core.Tournaments;

namespace Arena.Tests;

public sealed class CombatSessionServiceTests
{
    [Fact]
    public void CreateMatchRequest_WhenReadyMatchIsSelected_MapsBracketTeamsIntoCombatDefinitions()
    {
        var tournamentFlowService = new TournamentFlowService(new TournamentBracketService(), new EvolutionPhaseService());
        tournamentFlowService.StartTournament(CreateSeededTeams());
        var service = new CombatSessionService(tournamentFlowService, new CombatMatchRunner());

        var request = service.CreateMatchRequest("W1");

        Assert.Equal("W1", request.MatchId);
        Assert.Equal(TimeSpan.FromSeconds(60), request.RoundDuration);
        Assert.Equal(2, request.TeamA.Fighters.Count);
        Assert.Equal(2, request.TeamB.Fighters.Count);
        Assert.Contains(request.TeamA.Fighters, fighter => fighter.Role == RoleType.Melee);
        Assert.Contains(request.TeamA.Fighters, fighter => fighter.Role == RoleType.Ranged);
        Assert.Contains(request.TeamB.Fighters, fighter => fighter.Role == RoleType.Melee);
        Assert.Contains(request.TeamB.Fighters, fighter => fighter.Role == RoleType.Ranged);
    }

    private static IReadOnlyList<Team> CreateSeededTeams()
    {
        return Enumerable.Range(1, 8).Select(CreateTeam).ToArray();
    }

    private static Team CreateTeam(int seed)
    {
        return new Team(
            Guid.NewGuid(),
            $"Team {seed}",
            new[]
            {
                new PlayerSlot(new UserProfile(Guid.NewGuid(), $"Team{seed}Melee"), RoleType.Melee, $"melee-{seed}"),
                new PlayerSlot(new UserProfile(Guid.NewGuid(), $"Team{seed}Ranged"), RoleType.Ranged, $"ranged-{seed}")
            });
    }
}