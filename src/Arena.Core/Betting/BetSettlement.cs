namespace Arena.Core.Betting;

/// <summary>
/// Describes the outcome of resolving a bet after a round completes.
/// </summary>
public sealed record BetSettlement(Guid SpectatorId, string MatchId, int Stake, int GrossPayout, int NetChange, bool Won);