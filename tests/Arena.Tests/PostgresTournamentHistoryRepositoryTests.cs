using Arena.Core.Tournaments;
using Arena.Infrastructure.Persistence;

namespace Arena.Tests;

public sealed class PostgresTournamentHistoryRepositoryTests
{
    [Fact]
    public void SaveAndLoadRoundTrip_WhenPostgresConfigured_PersistsSummaryDetailsStandingsAndUsers()
    {
        var connectionString = Environment.GetEnvironmentVariable("ARENA_POSTGRES_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        var repository = new PostgresTournamentHistoryRepository(connectionString);
        repository.EnsureCreated();

        var tournamentId = Guid.NewGuid();
        var completedAt = DateTimeOffset.UtcNow;
        var firstUserId = Guid.NewGuid();
        var secondUserId = Guid.NewGuid();

        repository.Save(
            new TournamentHistoryEntry(
                tournamentId,
                completedAt,
                "Champion",
                "RunnerUp",
                "Third",
                "TopBettor",
                1400,
                "integration roundtrip",
                "{}"));

        repository.SaveMatchDetails(
            tournamentId,
            [
                new TournamentMatchEntry(
                    tournamentId,
                    "W1",
                    BracketSide.Winners,
                    1,
                    1,
                    "Alpha",
                    "Beta",
                    "Alpha",
                    "Beta",
                    completedAt)
            ]);

        repository.SaveBettorStandings(
            tournamentId,
            [
                new TournamentBettorStandingEntry(tournamentId, firstUserId, "Ava", 1500, 1),
                new TournamentBettorStandingEntry(tournamentId, secondUserId, "Ben", 1200, 2)
            ]);

        repository.UpsertUsers(
            [
                new PersistedUserEntry(firstUserId, "Ava", 1500, completedAt),
                new PersistedUserEntry(secondUserId, "Ben", 1200, completedAt)
            ]);
        repository.SaveTournamentUsers(tournamentId, [firstUserId, secondUserId]);

        var historyEntry = repository.GetRecent(100).Single(entry => entry.TournamentId == tournamentId);
        var match = Assert.Single(repository.GetMatchDetails(tournamentId));
        var standings = repository.GetBettorStandings(tournamentId);
        var users = repository.GetTournamentUsers(tournamentId);

        Assert.Equal("Champion", historyEntry.ChampionTeamName);
        Assert.Equal("W1", match.MatchId);
        Assert.Collection(
            standings,
            first => Assert.Equal("Ava", first.Username),
            second => Assert.Equal("Ben", second.Username));
        Assert.Collection(
            users,
            first => Assert.Equal("Ava", first.Username),
            second => Assert.Equal("Ben", second.Username));
    }
}
