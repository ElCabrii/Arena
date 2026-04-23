namespace Arena.Infrastructure.Persistence;

/// <summary>
/// Defines history persistence operations used by the app shell.
/// </summary>
public interface ITournamentHistoryRepository
{
    /// <summary>
    /// Ensures required persistence structures exist.
    /// </summary>
    void EnsureCreated();

    /// <summary>
    /// Saves one completed tournament summary.
    /// </summary>
    void Save(TournamentHistoryEntry entry);

    /// <summary>
    /// Returns most recent history summaries.
    /// </summary>
    IReadOnlyList<TournamentHistoryEntry> GetRecent(int maxCount);

    /// <summary>
    /// Saves all bracket match details for one tournament.
    /// </summary>
    void SaveMatchDetails(Guid tournamentId, IEnumerable<TournamentMatchEntry> matches);

    /// <summary>
    /// Saves all bettor standings for one tournament.
    /// </summary>
    void SaveBettorStandings(Guid tournamentId, IEnumerable<TournamentBettorStandingEntry> standings);

    /// <summary>
    /// Returns bracket match details for one tournament.
    /// </summary>
    IReadOnlyList<TournamentMatchEntry> GetMatchDetails(Guid tournamentId);

    /// <summary>
    /// Returns bettor standings for one tournament.
    /// </summary>
    IReadOnlyList<TournamentBettorStandingEntry> GetBettorStandings(Guid tournamentId);

    /// <summary>
    /// Upserts user profiles that participated in tournaments.
    /// </summary>
    void UpsertUsers(IEnumerable<PersistedUserEntry> users);

    /// <summary>
    /// Saves the participant user mapping for one tournament.
    /// </summary>
    void SaveTournamentUsers(Guid tournamentId, IEnumerable<Guid> userIds);

    /// <summary>
    /// Returns all known users for one tournament.
    /// </summary>
    IReadOnlyList<PersistedUserEntry> GetTournamentUsers(Guid tournamentId);
}
