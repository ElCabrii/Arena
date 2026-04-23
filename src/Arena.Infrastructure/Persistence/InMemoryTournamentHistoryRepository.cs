namespace Arena.Infrastructure.Persistence;

/// <summary>
/// In-memory fallback repository used when PostgreSQL is not configured.
/// </summary>
public sealed class InMemoryTournamentHistoryRepository : ITournamentHistoryRepository
{
    private readonly List<TournamentHistoryEntry> entries = [];
    private readonly Dictionary<Guid, List<TournamentMatchEntry>> matchEntriesByTournament = [];
    private readonly Dictionary<Guid, List<TournamentBettorStandingEntry>> bettorStandingsByTournament = [];
    private readonly Dictionary<Guid, PersistedUserEntry> usersById = [];
    private readonly Dictionary<Guid, List<Guid>> tournamentUsers = [];
    private readonly object gate = new();

    public InMemoryTournamentHistoryRepository(IEnumerable<TournamentHistoryEntry>? seedEntries = null)
    {
        if (seedEntries is null)
        {
            return;
        }

        entries.AddRange(seedEntries);
    }

    public void EnsureCreated()
    {
        // No-op for in-memory repository.
    }

    public IReadOnlyList<TournamentHistoryEntry> GetRecent(int maxCount)
    {
        if (maxCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxCount), "Max count must be greater than zero.");
        }

        lock (gate)
        {
            return entries
                .OrderByDescending(entry => entry.CompletedAt)
                .Take(maxCount)
                .ToArray();
        }
    }

    public void Save(TournamentHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        lock (gate)
        {
            entries.RemoveAll(existing => existing.TournamentId == entry.TournamentId);
            entries.Add(entry);
        }
    }

    public void SaveMatchDetails(Guid tournamentId, IEnumerable<TournamentMatchEntry> matches)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament id must be a non-empty GUID.", nameof(tournamentId));
        }

        ArgumentNullException.ThrowIfNull(matches);

        var copied = matches.ToList();
        lock (gate)
        {
            matchEntriesByTournament[tournamentId] = copied;
        }
    }

    public void SaveBettorStandings(Guid tournamentId, IEnumerable<TournamentBettorStandingEntry> standings)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament id must be a non-empty GUID.", nameof(tournamentId));
        }

        ArgumentNullException.ThrowIfNull(standings);

        var copied = standings.ToList();
        lock (gate)
        {
            bettorStandingsByTournament[tournamentId] = copied;
        }
    }

    public IReadOnlyList<TournamentMatchEntry> GetMatchDetails(Guid tournamentId)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament id must be a non-empty GUID.", nameof(tournamentId));
        }

        lock (gate)
        {
            return matchEntriesByTournament.TryGetValue(tournamentId, out var entries)
                ? entries.OrderBy(match => match.Sequence).ToArray()
                : Array.Empty<TournamentMatchEntry>();
        }
    }

    public IReadOnlyList<TournamentBettorStandingEntry> GetBettorStandings(Guid tournamentId)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament id must be a non-empty GUID.", nameof(tournamentId));
        }

        lock (gate)
        {
            return bettorStandingsByTournament.TryGetValue(tournamentId, out var standings)
                ? standings.OrderBy(entry => entry.Rank).ToArray()
                : Array.Empty<TournamentBettorStandingEntry>();
        }
    }

    public void UpsertUsers(IEnumerable<PersistedUserEntry> users)
    {
        ArgumentNullException.ThrowIfNull(users);

        lock (gate)
        {
            foreach (var user in users)
            {
                usersById[user.UserId] = user;
            }
        }
    }

    public void SaveTournamentUsers(Guid tournamentId, IEnumerable<Guid> userIds)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament id must be a non-empty GUID.", nameof(tournamentId));
        }

        ArgumentNullException.ThrowIfNull(userIds);

        lock (gate)
        {
            tournamentUsers[tournamentId] = userIds
                .Where(userId => userId != Guid.Empty)
                .Distinct()
                .ToList();
        }
    }

    public IReadOnlyList<PersistedUserEntry> GetTournamentUsers(Guid tournamentId)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament id must be a non-empty GUID.", nameof(tournamentId));
        }

        lock (gate)
        {
            if (!tournamentUsers.TryGetValue(tournamentId, out var userIds))
            {
                return Array.Empty<PersistedUserEntry>();
            }

            return userIds
                .Select(userId => usersById.GetValueOrDefault(userId))
                .Where(entry => entry is not null)
                .Cast<PersistedUserEntry>()
                .OrderBy(entry => entry.Username, StringComparer.Ordinal)
                .ToArray();
        }
    }
}
