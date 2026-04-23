using Arena.Infrastructure.Persistence;
using Arena.Core.Tournaments;

namespace Arena.Tests;

public sealed class TournamentHistoryRepositoryTests
{
    [Fact]
    public void SaveAndGetRecent_WhenEntriesExist_ReturnsDescendingCompletionOrder()
    {
        var repository = new InMemoryTournamentHistoryRepository();

        repository.Save(CreateEntry(Guid.NewGuid(), DateTimeOffset.Parse("2026-04-23T12:00:00Z"), "A"));
        repository.Save(CreateEntry(Guid.NewGuid(), DateTimeOffset.Parse("2026-04-23T14:00:00Z"), "B"));
        repository.Save(CreateEntry(Guid.NewGuid(), DateTimeOffset.Parse("2026-04-23T13:00:00Z"), "C"));

        var recent = repository.GetRecent(2);

        Assert.Collection(
            recent,
            first => Assert.Equal("B", first.ChampionTeamName),
            second => Assert.Equal("C", second.ChampionTeamName));
    }

    [Fact]
    public void Save_WhenTournamentIdAlreadyExists_ReplacesExistingEntry()
    {
        var repository = new InMemoryTournamentHistoryRepository();
        var tournamentId = Guid.NewGuid();

        repository.Save(CreateEntry(tournamentId, DateTimeOffset.Parse("2026-04-23T12:00:00Z"), "Alpha"));
        repository.Save(CreateEntry(tournamentId, DateTimeOffset.Parse("2026-04-23T13:00:00Z"), "Omega"));

        var entries = repository.GetRecent(10);

        var single = Assert.Single(entries);
        Assert.Equal("Omega", single.ChampionTeamName);
        Assert.Equal(DateTimeOffset.Parse("2026-04-23T13:00:00Z"), single.CompletedAt);
    }

    [Fact]
    public void SaveMatchDetailsAndGetMatchDetails_WhenStored_ReturnsSequenceOrder()
    {
        var repository = new InMemoryTournamentHistoryRepository();
        var tournamentId = Guid.NewGuid();

        repository.SaveMatchDetails(
            tournamentId,
            [
                new TournamentMatchEntry(tournamentId, "W2", BracketSide.Winners, 1, 2, "A", "B", "A", "B", DateTimeOffset.Parse("2026-04-23T12:30:00Z")),
                new TournamentMatchEntry(tournamentId, "W1", BracketSide.Winners, 1, 1, "C", "D", "C", "D", DateTimeOffset.Parse("2026-04-23T12:00:00Z"))
            ]);

        var details = repository.GetMatchDetails(tournamentId);

        Assert.Collection(
            details,
            first => Assert.Equal("W1", first.MatchId),
            second => Assert.Equal("W2", second.MatchId));
    }

    [Fact]
    public void SaveBettorStandingsAndGetBettorStandings_WhenStored_ReturnsRankOrder()
    {
        var repository = new InMemoryTournamentHistoryRepository();
        var tournamentId = Guid.NewGuid();

        repository.SaveBettorStandings(
            tournamentId,
            [
                new TournamentBettorStandingEntry(tournamentId, Guid.NewGuid(), "Beta", 900, 2),
                new TournamentBettorStandingEntry(tournamentId, Guid.NewGuid(), "Alpha", 1200, 1)
            ]);

        var standings = repository.GetBettorStandings(tournamentId);

        Assert.Collection(
            standings,
            first => Assert.Equal("Alpha", first.Username),
            second => Assert.Equal("Beta", second.Username));
    }

    [Fact]
    public void UpsertUsersAndGetTournamentUsers_WhenStored_ReturnsAlphabeticalUsers()
    {
        var repository = new InMemoryTournamentHistoryRepository();
        var tournamentId = Guid.NewGuid();
        var alphaId = Guid.NewGuid();
        var betaId = Guid.NewGuid();

        repository.UpsertUsers(
            [
                new PersistedUserEntry(betaId, "Beta", 100, DateTimeOffset.Parse("2026-04-23T12:00:00Z")),
                new PersistedUserEntry(alphaId, "Alpha", 200, DateTimeOffset.Parse("2026-04-23T12:00:00Z"))
            ]);
        repository.SaveTournamentUsers(tournamentId, [betaId, alphaId]);

        var users = repository.GetTournamentUsers(tournamentId);

        Assert.Collection(
            users,
            first => Assert.Equal("Alpha", first.Username),
            second => Assert.Equal("Beta", second.Username));
    }

    [Fact]
    public void SaveTournamentUsers_WhenCalledAgain_ReplacesExistingMappings()
    {
        var repository = new InMemoryTournamentHistoryRepository();
        var tournamentId = Guid.NewGuid();
        var firstUserId = Guid.NewGuid();
        var secondUserId = Guid.NewGuid();

        repository.UpsertUsers(
            [
                new PersistedUserEntry(firstUserId, "First", 0, DateTimeOffset.Parse("2026-04-23T12:00:00Z")),
                new PersistedUserEntry(secondUserId, "Second", 0, DateTimeOffset.Parse("2026-04-23T12:00:00Z"))
            ]);

        repository.SaveTournamentUsers(tournamentId, [firstUserId]);
        repository.SaveTournamentUsers(tournamentId, [secondUserId]);

        var users = repository.GetTournamentUsers(tournamentId);

        var single = Assert.Single(users);
        Assert.Equal("Second", single.Username);
    }

    private static TournamentHistoryEntry CreateEntry(Guid tournamentId, DateTimeOffset completedAt, string championTeam)
    {
        return new TournamentHistoryEntry(
            tournamentId,
            completedAt,
            championTeam,
            "RunnerUp",
            "Third",
            "TopBettor",
            1200,
            "summary",
            "{}");
    }
}
