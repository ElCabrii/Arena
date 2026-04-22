using Arena.Core.Players;
using Arena.Core.Tournaments;

namespace Arena.Tests;

public sealed class TournamentBracketServiceTests
{
    [Fact]
    public void CreateBracket_WhenSeededTeamsProvided_AssignsOpeningMatchesBySeedOrder()
    {
        var teams = CreateSeededTeams();
        var service = new TournamentBracketService();

        var bracket = service.CreateBracket(teams);

        Assert.Equal(4, bracket.ReadyMatches.Count);
        Assert.Equal(teams[0].Id, bracket.GetMatch("W1").TeamAId);
        Assert.Equal(teams[7].Id, bracket.GetMatch("W1").TeamBId);
        Assert.Equal(teams[3].Id, bracket.GetMatch("W2").TeamAId);
        Assert.Equal(teams[4].Id, bracket.GetMatch("W2").TeamBId);
        Assert.Equal(teams[1].Id, bracket.GetMatch("W3").TeamAId);
        Assert.Equal(teams[6].Id, bracket.GetMatch("W3").TeamBId);
        Assert.Equal(teams[2].Id, bracket.GetMatch("W4").TeamAId);
        Assert.Equal(teams[5].Id, bracket.GetMatch("W4").TeamBId);
    }

    [Fact]
    public void RecordMatchResult_WhenTeamLosesTwice_MarksTeamAsEliminated()
    {
        var teams = CreateSeededTeams();
        var service = new TournamentBracketService();
        var bracket = service.CreateBracket(teams);

        service.RecordMatchResult(bracket, "W1", teams[0].Id);
        service.RecordMatchResult(bracket, "W2", teams[3].Id);
        service.RecordMatchResult(bracket, "L1", teams[4].Id);

        var eliminatedTeamState = bracket.GetTeamState(teams[7].Id);
        Assert.Equal(2, eliminatedTeamState.LossCount);
        Assert.Equal(TeamTournamentStatus.Eliminated, eliminatedTeamState.Status);
        Assert.Equal(teams[4].Id, bracket.GetMatch("L3").TeamAId);
    }

    [Fact]
    public void RecordMatchResult_WhenTournamentCompletes_SetsPodiumTeams()
    {
        var teams = CreateSeededTeams();
        var service = new TournamentBracketService();
        var bracket = service.CreateBracket(teams);

        service.RecordMatchResult(bracket, "W1", teams[0].Id);
        service.RecordMatchResult(bracket, "W2", teams[3].Id);
        service.RecordMatchResult(bracket, "W3", teams[1].Id);
        service.RecordMatchResult(bracket, "W4", teams[2].Id);
        service.RecordMatchResult(bracket, "L1", teams[4].Id);
        service.RecordMatchResult(bracket, "L2", teams[5].Id);
        service.RecordMatchResult(bracket, "W5", teams[0].Id);
        service.RecordMatchResult(bracket, "W6", teams[1].Id);
        service.RecordMatchResult(bracket, "L3", teams[2].Id);
        service.RecordMatchResult(bracket, "L4", teams[3].Id);
        service.RecordMatchResult(bracket, "W7", teams[0].Id);
        service.RecordMatchResult(bracket, "L5", teams[2].Id);
        service.RecordMatchResult(bracket, "L6", teams[1].Id);
        service.RecordMatchResult(bracket, "GF", teams[0].Id);

        Assert.True(bracket.IsCompleted);
        Assert.Equal(teams[0].Id, bracket.ChampionTeamId);
        Assert.Equal(teams[1].Id, bracket.RunnerUpTeamId);
        Assert.Equal(teams[2].Id, bracket.ThirdPlaceTeamId);
        Assert.Equal(TeamTournamentStatus.Champion, bracket.GetTeamState(teams[0].Id).Status);
        Assert.Equal(TeamTournamentStatus.RunnerUp, bracket.GetTeamState(teams[1].Id).Status);
        Assert.Equal(TeamTournamentStatus.ThirdPlace, bracket.GetTeamState(teams[2].Id).Status);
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