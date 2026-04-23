using Arena.Core.Tournaments;

namespace Arena.Infrastructure.Persistence;

/// <summary>
/// Represents one persisted bracket match detail row.
/// </summary>
public sealed record TournamentMatchEntry(
    Guid TournamentId,
    string MatchId,
    BracketSide Side,
    int Round,
    int Sequence,
    string TeamAName,
    string TeamBName,
    string WinnerTeamName,
    string LoserTeamName,
    DateTimeOffset? CompletedAt);
