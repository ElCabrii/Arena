using Arena.App.Services;
using Arena.Core.Evolution;
using Arena.Core.Players;
using Arena.Core.Tournaments;

namespace Arena.Tests;

public sealed class TournamentFlowServiceTests
{
    [Fact]
    public void ResolveMatch_WhenRoundCompletes_BlocksBracketUntilEvolutionIsApplied()
    {
        var service = new TournamentFlowService(new TournamentBracketService(), new EvolutionPhaseService());
        var teams = CreateSeededTeams();

        service.StartTournament(teams);

        var openingMatch = Assert.Single(service.GetReadyMatches().Where(match => match.Id == "W1"));
        service.ResolveMatch(openingMatch.Id, openingMatch.TeamAId!.Value);

        Assert.True(service.HasPendingEvolution);
        Assert.Empty(service.GetReadyMatches());

        var pendingTeams = service.PendingEvolutionTeams;
        foreach (var team in pendingTeams)
        {
            service.ApplyEvolution(
                team.Id,
                team.Players.Select(
                    player => new EvolutionChoice(
                        player.PlayerId,
                        $"{player.CurrentAbilityId}-next",
                        StatBuffType.Health)));
        }

        Assert.False(service.HasPendingEvolution);
        Assert.NotEmpty(service.GetReadyMatches());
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