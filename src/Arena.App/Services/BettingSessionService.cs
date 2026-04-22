using Arena.App.Models;
using Arena.Core.Betting;
using Arena.Core.Players;

namespace Arena.App.Services;

public sealed class BettingSessionService
{
    private readonly Dictionary<Guid, int> balances = [];
    private readonly BetSettlementService betSettlementService;
    private readonly List<Bet> openBets = [];
    private readonly Dictionary<Guid, UserProfile> spectators = [];
    private readonly List<BetSettlement> settledBets = [];

    public BettingSessionService(BetSettlementService betSettlementService)
    {
        this.betSettlementService = betSettlementService ?? throw new ArgumentNullException(nameof(betSettlementService));
    }

    public int StartingBalance => 1000;

    public void EnsureMockBets(string matchId, Guid teamAId, Guid teamBId, Guid? excludedSpectatorId = null)
    {
        foreach (var spectator in spectators.Values.OrderBy(profile => profile.Username))
        {
            if (excludedSpectatorId == spectator.Id || HasBetForMatch(spectator.Id, matchId))
            {
                continue;
            }

            var balance = GetBalance(spectator.Id);
            if (balance <= 0)
            {
                continue;
            }

            var stake = Math.Max(50, balance / ((spectator.Username.Length % 3) + 4));
            var adjustedStake = Math.Min(stake, balance);
            var predictedWinner = spectator.Username.Length % 2 == 0 ? teamAId : teamBId;
            PlaceBet(spectator.Id, matchId, predictedWinner, adjustedStake);
        }
    }

    public int GetBalance(Guid spectatorId)
    {
        if (!balances.TryGetValue(spectatorId, out var balance))
        {
            throw new KeyNotFoundException($"Spectator '{spectatorId}' is not registered in the betting session.");
        }

        return balance;
    }

    public IReadOnlyList<SpectatorBalanceSnapshot> GetLeaderboard()
    {
        return spectators.Values
            .Select(profile => new SpectatorBalanceSnapshot(profile.Id, profile.Username, balances.GetValueOrDefault(profile.Id, StartingBalance)))
            .OrderByDescending(entry => entry.TournamentBalance)
            .ThenBy(entry => entry.Username, StringComparer.Ordinal)
            .ToArray();
    }

    public IReadOnlyList<Bet> GetOpenBets(string matchId)
    {
        if (string.IsNullOrWhiteSpace(matchId))
        {
            throw new ArgumentException("Match id is required.", nameof(matchId));
        }

        var trimmedMatchId = matchId.Trim();
        return openBets
            .Where(bet => string.Equals(bet.MatchId, trimmedMatchId, StringComparison.Ordinal))
            .OrderByDescending(bet => bet.Amount)
            .ToArray();
    }

    public string GetSpectatorName(Guid spectatorId)
    {
        if (!spectators.TryGetValue(spectatorId, out var spectator))
        {
            throw new KeyNotFoundException($"Spectator '{spectatorId}' is not registered in the betting session.");
        }

        return spectator.Username;
    }

    public bool HasBetForMatch(Guid spectatorId, string matchId)
    {
        return openBets.Any(
            bet => bet.SpectatorId == spectatorId && string.Equals(bet.MatchId, matchId, StringComparison.Ordinal));
    }

    public void InitializeTournament(IEnumerable<UserProfile> tournamentSpectators)
    {
        ArgumentNullException.ThrowIfNull(tournamentSpectators);

        Reset();

        foreach (var spectator in tournamentSpectators.DistinctBy(profile => profile.Id))
        {
            spectators[spectator.Id] = spectator;
            balances[spectator.Id] = StartingBalance;
        }
    }

    public void PlaceBet(Guid spectatorId, string matchId, Guid predictedWinnerTeamId, int amount)
    {
        if (!spectators.ContainsKey(spectatorId))
        {
            throw new InvalidOperationException("The selected spectator is not registered for this tournament.");
        }

        if (string.IsNullOrWhiteSpace(matchId))
        {
            throw new ArgumentException("Match id is required.", nameof(matchId));
        }

        if (predictedWinnerTeamId == Guid.Empty)
        {
            throw new ArgumentException("Predicted winner id must be a non-empty GUID.", nameof(predictedWinnerTeamId));
        }

        if (amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Bet amount must be greater than zero.");
        }

        if (amount > GetBalance(spectatorId))
        {
            throw new InvalidOperationException("A spectator cannot bet more than the current tournament balance.");
        }

        if (HasBetForMatch(spectatorId, matchId.Trim()))
        {
            throw new InvalidOperationException("Each spectator can only place one active bet per round.");
        }

        openBets.Add(new Bet(Guid.NewGuid(), spectatorId, matchId.Trim(), predictedWinnerTeamId, amount));
    }

    public void RegisterSpectator(UserProfile spectator)
    {
        ArgumentNullException.ThrowIfNull(spectator);

        if (spectators.ContainsKey(spectator.Id))
        {
            return;
        }

        spectators[spectator.Id] = spectator;
        balances[spectator.Id] = StartingBalance;
    }

    public void Reset()
    {
        spectators.Clear();
        balances.Clear();
        openBets.Clear();
        settledBets.Clear();
    }

    public IReadOnlyList<BetSettlement> SettleMatch(string matchId, Guid winningTeamId)
    {
        if (string.IsNullOrWhiteSpace(matchId))
        {
            throw new ArgumentException("Match id is required.", nameof(matchId));
        }

        var trimmedMatchId = matchId.Trim();
        var matchBets = openBets
            .Where(bet => string.Equals(bet.MatchId, trimmedMatchId, StringComparison.Ordinal))
            .ToArray();

        var settlements = betSettlementService.SettleBets(matchBets, winningTeamId);

        foreach (var settlement in settlements)
        {
            balances[settlement.SpectatorId] += settlement.NetChange;
            settledBets.Add(settlement);
        }

        openBets.RemoveAll(bet => string.Equals(bet.MatchId, trimmedMatchId, StringComparison.Ordinal));
        return settlements;
    }
}