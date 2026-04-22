namespace Arena.Core.Betting;

/// <summary>
/// Resolves spectator wagers using a pooled payout model for each round.
/// </summary>
public sealed class BetSettlementService
{
    /// <summary>
    /// Settles a batch of bets for a completed round.
    /// </summary>
    public IReadOnlyList<BetSettlement> SettleBets(IEnumerable<Bet> bets, Guid winningTeamId)
    {
        ArgumentNullException.ThrowIfNull(bets);

        if (winningTeamId == Guid.Empty)
        {
            throw new ArgumentException("Winning team id must be a non-empty GUID.", nameof(winningTeamId));
        }

        var betList = bets.ToList();
        var matchIds = betList.Select(bet => bet.MatchId).Distinct(StringComparer.Ordinal).ToArray();
        if (matchIds.Length > 1)
        {
            throw new ArgumentException("Bets from different matches cannot be settled as one pool.", nameof(bets));
        }

        var totalWinningStake = betList
            .Where(bet => bet.PredictedWinnerTeamId == winningTeamId)
            .Sum(bet => bet.Amount);

        var totalLosingStake = betList
            .Where(bet => bet.PredictedWinnerTeamId != winningTeamId)
            .Sum(bet => bet.Amount);

        return betList
            .Select(bet => CreateSettlement(bet, winningTeamId, totalWinningStake, totalLosingStake))
            .ToArray();
    }

    /// <summary>
    /// Aggregates settled bets into a descending leaderboard using tournament balances.
    /// </summary>
    public IReadOnlyList<SpectatorLeaderboardEntry> BuildLeaderboard(
        IEnumerable<Guid> spectatorIds,
        IEnumerable<BetSettlement> settlements,
        int startingBalance)
    {
        ArgumentNullException.ThrowIfNull(spectatorIds);
        ArgumentNullException.ThrowIfNull(settlements);

        if (startingBalance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(startingBalance), "Starting balance cannot be negative.");
        }

        var spectatorIdList = spectatorIds.Distinct().ToArray();
        var balanceAdjustments = settlements
            .GroupBy(settlement => settlement.SpectatorId)
            .ToDictionary(group => group.Key, group => group.Sum(settlement => settlement.NetChange));

        return spectatorIdList
            .Select(spectatorId => new SpectatorLeaderboardEntry(
                spectatorId,
                startingBalance + balanceAdjustments.GetValueOrDefault(spectatorId)))
            .OrderByDescending(entry => entry.TournamentBalance)
            .ThenBy(entry => entry.SpectatorId)
            .ToArray();
    }

    private static BetSettlement CreateSettlement(Bet bet, Guid winningTeamId, int totalWinningStake, int totalLosingStake)
    {
        var won = bet.PredictedWinnerTeamId == winningTeamId;
        var pooledProfit = won && totalWinningStake > 0
            ? bet.Amount * totalLosingStake / totalWinningStake
            : 0;
        var grossPayout = won ? bet.Amount + pooledProfit : 0;
        var netChange = won ? pooledProfit : -bet.Amount;

        return new BetSettlement(bet.SpectatorId, bet.MatchId, bet.Amount, grossPayout, netChange, won);
    }
}