using Arena.App.Services;
using Arena.Core.Betting;
using Arena.Core.Players;

namespace Arena.Tests;

public sealed class AppBettingSessionServiceTests
{
    [Fact]
    public void PlaceBet_WhenStakeMatchesBalance_AllInBetIsAcceptedAndSettled()
    {
        var spectatorOne = new UserProfile(Guid.NewGuid(), "Mika");
        var spectatorTwo = new UserProfile(Guid.NewGuid(), "Rune");
        var winningTeamId = Guid.NewGuid();
        var losingTeamId = Guid.NewGuid();
        var service = new BettingSessionService(new BetSettlementService());

        service.InitializeTournament(new[] { spectatorOne, spectatorTwo });

        service.PlaceBet(spectatorOne.Id, "W1", winningTeamId, 1000);
        service.PlaceBet(spectatorTwo.Id, "W1", losingTeamId, 500);
        service.SettleMatch("W1", winningTeamId);

        Assert.Collection(
            service.GetLeaderboard(),
            entry =>
            {
                Assert.Equal(spectatorOne.Id, entry.SpectatorId);
                Assert.Equal(1500, entry.TournamentBalance);
            },
            entry =>
            {
                Assert.Equal(spectatorTwo.Id, entry.SpectatorId);
                Assert.Equal(500, entry.TournamentBalance);
            });
    }
}