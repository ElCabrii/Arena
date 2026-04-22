using Arena.Core.Betting;

namespace Arena.Tests;

public sealed class BetSettlementServiceTests
{
    [Fact]
    public void SettleBets_WhenWinnerIsKnown_UsesPooledPayoutsAndTournamentBalances()
    {
        var winningTeamId = Guid.NewGuid();
        var losingTeamId = Guid.NewGuid();
        var spectatorOne = Guid.NewGuid();
        var spectatorTwo = Guid.NewGuid();
        var spectatorThree = Guid.NewGuid();
        const int startingBalance = 1000;
        var service = new BetSettlementService();

        var settlements = service.SettleBets(
            new[]
            {
                new Bet(Guid.NewGuid(), spectatorOne, "W1", winningTeamId, 50),
                new Bet(Guid.NewGuid(), spectatorTwo, "W1", losingTeamId, 30),
                new Bet(Guid.NewGuid(), spectatorThree, "W1", winningTeamId, 10)
            },
            winningTeamId);

        var spectatorOneSettlement = Assert.Single(settlements.Where(settlement => settlement.SpectatorId == spectatorOne));
        Assert.True(spectatorOneSettlement.Won);
        Assert.Equal(75, spectatorOneSettlement.GrossPayout);
        Assert.Equal(25, spectatorOneSettlement.NetChange);

        var spectatorThreeSettlement = Assert.Single(settlements.Where(settlement => settlement.SpectatorId == spectatorThree));
        Assert.Equal(15, spectatorThreeSettlement.GrossPayout);
        Assert.Equal(5, spectatorThreeSettlement.NetChange);

        var leaderboard = service.BuildLeaderboard(
            new[] { spectatorOne, spectatorTwo, spectatorThree },
            settlements,
            startingBalance);

        Assert.Collection(
            leaderboard,
            entry =>
            {
                Assert.Equal(spectatorOne, entry.SpectatorId);
                Assert.Equal(1025, entry.TournamentBalance);
            },
            entry =>
            {
                Assert.Equal(spectatorThree, entry.SpectatorId);
                Assert.Equal(1005, entry.TournamentBalance);
            },
            entry =>
            {
                Assert.Equal(spectatorTwo, entry.SpectatorId);
                Assert.Equal(970, entry.TournamentBalance);
            });
    }

    [Fact]
    public void SettleBets_WhenPoolDoesNotDivideEvenly_RoundsDownEachWinnerShare()
    {
        var winningTeamId = Guid.NewGuid();
        var losingTeamId = Guid.NewGuid();
        var service = new BetSettlementService();

        var settlements = service.SettleBets(
            new[]
            {
                new Bet(Guid.NewGuid(), Guid.NewGuid(), "W1", winningTeamId, 50),
                new Bet(Guid.NewGuid(), Guid.NewGuid(), "W1", winningTeamId, 30),
                new Bet(Guid.NewGuid(), Guid.NewGuid(), "W1", losingTeamId, 15)
            },
            winningTeamId);

        var winningSettlements = settlements.Where(settlement => settlement.Won).OrderByDescending(settlement => settlement.Stake).ToArray();

        Assert.Equal(59, winningSettlements[0].GrossPayout);
        Assert.Equal(9, winningSettlements[0].NetChange);
        Assert.Equal(35, winningSettlements[1].GrossPayout);
        Assert.Equal(5, winningSettlements[1].NetChange);
    }
}