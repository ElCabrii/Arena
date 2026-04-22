using Arena.Core.Evolution;
using Arena.Core.Players;

namespace Arena.Tests;

public sealed class EvolutionPhaseServiceTests
{
    [Fact]
    public void ApplyChoices_WhenPlayersSubmitValidChoices_ReplacesAbilitiesAndAddsBuffs()
    {
        var team = CreateTeam(1);
        var meleePlayer = team.Players.Single(player => player.Role == RoleType.Melee);
        var rangedPlayer = team.Players.Single(player => player.Role == RoleType.Ranged);
        var service = new EvolutionPhaseService();

        service.ApplyChoices(
            team,
            new[]
            {
                new EvolutionChoice(meleePlayer.PlayerId, "guard-breaker", StatBuffType.Health),
                new EvolutionChoice(rangedPlayer.PlayerId, "piercing-bolt", StatBuffType.MoveSpeed)
            });

        Assert.Equal("guard-breaker", meleePlayer.CurrentAbilityId);
        Assert.Equal(StatBuffType.Health, Assert.Single(meleePlayer.Buffs));
        Assert.Equal("piercing-bolt", rangedPlayer.CurrentAbilityId);
        Assert.Equal(StatBuffType.MoveSpeed, Assert.Single(rangedPlayer.Buffs));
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