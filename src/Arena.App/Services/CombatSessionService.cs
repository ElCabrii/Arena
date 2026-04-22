using Arena.Combat;
using Arena.Core.Players;
using Arena.Core.Tournaments;

namespace Arena.App.Services;

public sealed class CombatSessionService
{
    private readonly CombatMatchRunner combatMatchRunner;
    private readonly TournamentFlowService tournamentFlowService;

    public CombatSessionService(TournamentFlowService tournamentFlowService, CombatMatchRunner combatMatchRunner)
    {
        this.tournamentFlowService = tournamentFlowService ?? throw new ArgumentNullException(nameof(tournamentFlowService));
        this.combatMatchRunner = combatMatchRunner ?? throw new ArgumentNullException(nameof(combatMatchRunner));
    }

    public CombatMatchRequest CreateMatchRequest(string matchId)
    {
        if (string.IsNullOrWhiteSpace(matchId))
        {
            throw new ArgumentException("Match id is required.", nameof(matchId));
        }

        var match = tournamentFlowService.GetMatch(matchId);
        if (match.State != BracketMatchState.Ready || !match.TeamAId.HasValue || !match.TeamBId.HasValue)
        {
            throw new InvalidOperationException("The selected match is not ready for combat.");
        }

        return new CombatMatchRequest(
            match.Id,
            CreateTeamDefinition(tournamentFlowService.GetTeam(match.TeamAId.Value)),
            CreateTeamDefinition(tournamentFlowService.GetTeam(match.TeamBId.Value)),
            TimeSpan.FromSeconds(60));
    }

    public Task<CombatRoundResult> RunMatchAsync(
        string matchId,
        IProgress<CombatMatchSnapshot>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return combatMatchRunner.RunAsync(CreateMatchRequest(matchId), progress, cancellationToken);
    }

    private static CombatTeamDefinition CreateTeamDefinition(Team team)
    {
        return new CombatTeamDefinition(
            team.Id,
            team.Name,
            team.Players
                .OrderBy(player => player.Role)
                .Select(CreateFighterDefinition)
                .ToArray());
    }

    private static CombatFighterDefinition CreateFighterDefinition(PlayerSlot player)
    {
        return new CombatFighterDefinition(
            player.PlayerId,
            player.Profile.Username,
            player.Role,
            player.CurrentAbilityId,
            player.Buffs);
    }
}