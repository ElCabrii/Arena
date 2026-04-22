namespace Arena.App.Models;

public sealed record SpectatorBalanceSnapshot(Guid SpectatorId, string Username, int TournamentBalance);