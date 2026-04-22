using System.Numerics;
using Arena.Combat;
using Arena.Core.Players;

namespace Arena.Tests;

public sealed class CombatMatchSimulatorTests
{
    [Fact]
    public void Step_WhenCombatAdvances_DealsDamageAndProducesARoundResult()
    {
        var simulator = new CombatMatchSimulator(CreateRequest(TimeSpan.FromSeconds(30)));
        var initialSnapshot = simulator.Snapshot;
        var input = new CombatInputFrame(new Vector2(1f, 0f), new Vector2(1f, 0f));

        for (var step = 0; step < 60; step++)
        {
            simulator.Step(TimeSpan.FromMilliseconds(100), input);
        }

        var midSnapshot = simulator.Snapshot;
        Assert.True(
            midSnapshot.TeamA.TotalHealth < initialSnapshot.TeamA.TotalHealth ||
            midSnapshot.TeamB.TotalHealth < initialSnapshot.TeamB.TotalHealth);

        for (var step = 0; step < 400 && simulator.Result is null; step++)
        {
            simulator.Step(TimeSpan.FromMilliseconds(100), input);
        }

        Assert.NotNull(simulator.Result);
        Assert.NotEqual(simulator.Result!.WinnerTeamId, simulator.Result.LoserTeamId);
    }

    private static CombatMatchRequest CreateRequest(TimeSpan duration)
    {
        return new CombatMatchRequest(
            "W1",
            new CombatTeamDefinition(
                Guid.NewGuid(),
                "Blue Team",
                new[]
                {
                    new CombatFighterDefinition(Guid.NewGuid(), "Blue Melee", RoleType.Melee, "melee-starter", Array.Empty<StatBuffType>()),
                    new CombatFighterDefinition(Guid.NewGuid(), "Blue Ranged", RoleType.Ranged, "ranged-starter", Array.Empty<StatBuffType>())
                }),
            new CombatTeamDefinition(
                Guid.NewGuid(),
                "Orange Team",
                new[]
                {
                    new CombatFighterDefinition(Guid.NewGuid(), "Orange Melee", RoleType.Melee, "melee-starter", Array.Empty<StatBuffType>()),
                    new CombatFighterDefinition(Guid.NewGuid(), "Orange Ranged", RoleType.Ranged, "ranged-starter", Array.Empty<StatBuffType>())
                }),
            duration);
    }
}