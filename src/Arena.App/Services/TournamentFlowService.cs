using Arena.Core.Evolution;
using Arena.Core.Players;
using Arena.Core.Tournaments;

namespace Arena.App.Services;

public sealed class TournamentFlowService
{
    private readonly TournamentBracketService bracketService;
    private readonly EvolutionPhaseService evolutionPhaseService;
    private readonly HashSet<Guid> pendingEvolutionTeamIds = [];

    public TournamentFlowService(TournamentBracketService bracketService, EvolutionPhaseService evolutionPhaseService)
    {
        this.bracketService = bracketService ?? throw new ArgumentNullException(nameof(bracketService));
        this.evolutionPhaseService = evolutionPhaseService ?? throw new ArgumentNullException(nameof(evolutionPhaseService));
    }

    public TournamentBracket? CurrentBracket { get; private set; }

    public bool HasPendingEvolution => pendingEvolutionTeamIds.Count > 0;

    public bool HasTournamentStarted => CurrentBracket is not null;

    public RoundResult? LastRoundResult { get; private set; }

    public IReadOnlyList<Team> PendingEvolutionTeams => CurrentBracket is null
        ? Array.Empty<Team>()
        : pendingEvolutionTeamIds.Select(GetTeam).ToArray();

    public void ApplyEvolution(Guid teamId, IEnumerable<EvolutionChoice> choices)
    {
        EnsureBracket();

        if (!pendingEvolutionTeamIds.Contains(teamId))
        {
            throw new InvalidOperationException("The selected team is not waiting on an evolution submission.");
        }

        evolutionPhaseService.ApplyChoices(GetTeam(teamId), choices);
        pendingEvolutionTeamIds.Remove(teamId);
    }

    public BracketMatch GetMatch(string matchId)
    {
        EnsureBracket();
        return CurrentBracket!.GetMatch(matchId);
    }

    public IReadOnlyList<BracketMatch> GetOrderedMatches()
    {
        return CurrentBracket?.Matches.Values
            .OrderBy(match => match.Sequence)
            .ToArray() ?? Array.Empty<BracketMatch>();
    }

    public IReadOnlyList<BracketMatch> GetReadyMatches()
    {
        if (CurrentBracket is null || HasPendingEvolution)
        {
            return Array.Empty<BracketMatch>();
        }

        return CurrentBracket.ReadyMatches;
    }

    public Team GetTeam(Guid teamId)
    {
        EnsureBracket();
        return CurrentBracket!.Teams[teamId];
    }

    public void Reset()
    {
        CurrentBracket = null;
        LastRoundResult = null;
        pendingEvolutionTeamIds.Clear();
    }

    public RoundResult ResolveMatch(string matchId, Guid winnerTeamId)
    {
        EnsureBracket();

        if (HasPendingEvolution)
        {
            throw new InvalidOperationException("Resolve the pending evolution phase before advancing another match.");
        }

        var match = CurrentBracket!.GetMatch(matchId);
        var participantIds = new[]
        {
            match.TeamAId ?? throw new InvalidOperationException("Team A is missing from the selected match."),
            match.TeamBId ?? throw new InvalidOperationException("Team B is missing from the selected match.")
        };

        var result = bracketService.RecordMatchResult(CurrentBracket, matchId, winnerTeamId);
        LastRoundResult = result;
        pendingEvolutionTeamIds.Clear();

        if (!CurrentBracket.IsCompleted)
        {
            foreach (var participantId in participantIds)
            {
                pendingEvolutionTeamIds.Add(participantId);
            }
        }

        return result;
    }

    public TournamentBracket StartTournament(IReadOnlyList<Team> seededTeams)
    {
        ArgumentNullException.ThrowIfNull(seededTeams);

        Reset();
        CurrentBracket = bracketService.CreateBracket(seededTeams);
        return CurrentBracket;
    }

    private void EnsureBracket()
    {
        if (CurrentBracket is null)
        {
            throw new InvalidOperationException("The tournament has not started yet.");
        }
    }
}