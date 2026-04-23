using Npgsql;
using System.Text.Json;

namespace Arena.Infrastructure.Persistence;

/// <summary>
/// PostgreSQL-backed tournament history persistence implementation.
/// </summary>
public sealed class PostgresTournamentHistoryRepository : ITournamentHistoryRepository
{
    private readonly string connectionString;

    public PostgresTournamentHistoryRepository(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ArgumentException("PostgreSQL connection string is required.", nameof(connectionString));
        }

        this.connectionString = connectionString.Trim();
    }

    public void EnsureCreated()
    {
        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS tournament_history (
                tournament_id UUID PRIMARY KEY,
                completed_at TIMESTAMPTZ NOT NULL,
                champion_team_name TEXT NOT NULL,
                runner_up_team_name TEXT NOT NULL,
                third_place_team_name TEXT NOT NULL,
                top_bettor_name TEXT NOT NULL,
                top_bettor_balance INTEGER NOT NULL,
                tournament_summary TEXT NOT NULL,
                summary_json JSONB NOT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_tournament_history_completed_at
                ON tournament_history (completed_at DESC);

            CREATE TABLE IF NOT EXISTS tournament_match_history (
                tournament_id UUID NOT NULL REFERENCES tournament_history(tournament_id) ON DELETE CASCADE,
                match_id TEXT NOT NULL,
                bracket_side INTEGER NOT NULL,
                bracket_round INTEGER NOT NULL,
                sequence INTEGER NOT NULL,
                team_a_name TEXT NOT NULL,
                team_b_name TEXT NOT NULL,
                winner_team_name TEXT NOT NULL,
                loser_team_name TEXT NOT NULL,
                completed_at TIMESTAMPTZ NULL,
                match_payload_json JSONB NOT NULL DEFAULT '{}'::jsonb,
                PRIMARY KEY (tournament_id, match_id)
            );

            ALTER TABLE tournament_match_history
                ADD COLUMN IF NOT EXISTS match_payload_json JSONB NOT NULL DEFAULT '{}'::jsonb;

            CREATE INDEX IF NOT EXISTS ix_tournament_match_history_sequence
                ON tournament_match_history (tournament_id, sequence);

            CREATE TABLE IF NOT EXISTS tournament_bettor_standings (
                tournament_id UUID NOT NULL REFERENCES tournament_history(tournament_id) ON DELETE CASCADE,
                spectator_id UUID NOT NULL,
                username TEXT NOT NULL,
                final_balance INTEGER NOT NULL,
                rank INTEGER NOT NULL,
                PRIMARY KEY (tournament_id, spectator_id)
            );

            CREATE INDEX IF NOT EXISTS ix_tournament_bettor_standings_rank
                ON tournament_bettor_standings (tournament_id, rank);

            CREATE TABLE IF NOT EXISTS users (
                user_id UUID PRIMARY KEY,
                username TEXT NOT NULL,
                total_bettor_score INTEGER NOT NULL,
                last_seen_at TIMESTAMPTZ NOT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_users_username
                ON users (username);

            CREATE TABLE IF NOT EXISTS tournament_users (
                tournament_id UUID NOT NULL REFERENCES tournament_history(tournament_id) ON DELETE CASCADE,
                user_id UUID NOT NULL REFERENCES users(user_id) ON DELETE CASCADE,
                PRIMARY KEY (tournament_id, user_id)
            );

            CREATE INDEX IF NOT EXISTS ix_tournament_users_user_id
                ON tournament_users (user_id);
            """;

        command.ExecuteNonQuery();
    }

    public IReadOnlyList<TournamentHistoryEntry> GetRecent(int maxCount)
    {
        if (maxCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxCount), "Max count must be greater than zero.");
        }

        var entries = new List<TournamentHistoryEntry>();

        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT
                tournament_id,
                completed_at,
                champion_team_name,
                runner_up_team_name,
                third_place_team_name,
                top_bettor_name,
                top_bettor_balance,
                tournament_summary,
                summary_json::text
            FROM tournament_history
            ORDER BY completed_at DESC
            LIMIT @max_count;
            """;
        command.Parameters.AddWithValue("max_count", maxCount);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            entries.Add(
                new TournamentHistoryEntry(
                    reader.GetGuid(0),
                    reader.GetFieldValue<DateTimeOffset>(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    reader.GetInt32(6),
                    reader.GetString(7),
                    reader.GetString(8)));
        }

        return entries;
    }

    public void Save(TournamentHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO tournament_history (
                tournament_id,
                completed_at,
                champion_team_name,
                runner_up_team_name,
                third_place_team_name,
                top_bettor_name,
                top_bettor_balance,
                tournament_summary,
                summary_json)
            VALUES (
                @tournament_id,
                @completed_at,
                @champion_team_name,
                @runner_up_team_name,
                @third_place_team_name,
                @top_bettor_name,
                @top_bettor_balance,
                @tournament_summary,
                CAST(@summary_json AS jsonb))
            ON CONFLICT (tournament_id) DO UPDATE SET
                completed_at = EXCLUDED.completed_at,
                champion_team_name = EXCLUDED.champion_team_name,
                runner_up_team_name = EXCLUDED.runner_up_team_name,
                third_place_team_name = EXCLUDED.third_place_team_name,
                top_bettor_name = EXCLUDED.top_bettor_name,
                top_bettor_balance = EXCLUDED.top_bettor_balance,
                tournament_summary = EXCLUDED.tournament_summary,
                summary_json = EXCLUDED.summary_json;
            """;

        command.Parameters.AddWithValue("tournament_id", entry.TournamentId);
        command.Parameters.AddWithValue("completed_at", entry.CompletedAt);
        command.Parameters.AddWithValue("champion_team_name", entry.ChampionTeamName);
        command.Parameters.AddWithValue("runner_up_team_name", entry.RunnerUpTeamName);
        command.Parameters.AddWithValue("third_place_team_name", entry.ThirdPlaceTeamName);
        command.Parameters.AddWithValue("top_bettor_name", entry.TopBettorName);
        command.Parameters.AddWithValue("top_bettor_balance", entry.TopBettorBalance);
        command.Parameters.AddWithValue("tournament_summary", entry.TournamentSummary);
        command.Parameters.AddWithValue("summary_json", entry.SummaryJson);

        command.ExecuteNonQuery();
    }

    public void SaveMatchDetails(Guid tournamentId, IEnumerable<TournamentMatchEntry> matches)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament id must be a non-empty GUID.", nameof(tournamentId));
        }

        ArgumentNullException.ThrowIfNull(matches);

        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();

        using var transaction = connection.BeginTransaction();

        using (var deleteCommand = connection.CreateCommand())
        {
            deleteCommand.Transaction = transaction;
            deleteCommand.CommandText = "DELETE FROM tournament_match_history WHERE tournament_id = @tournament_id;";
            deleteCommand.Parameters.AddWithValue("tournament_id", tournamentId);
            deleteCommand.ExecuteNonQuery();
        }

        foreach (var match in matches)
        {
            using var insertCommand = connection.CreateCommand();
            insertCommand.Transaction = transaction;
            insertCommand.CommandText = """
                INSERT INTO tournament_match_history (
                    tournament_id,
                    match_id,
                    bracket_side,
                    bracket_round,
                    sequence,
                    team_a_name,
                    team_b_name,
                    winner_team_name,
                    loser_team_name,
                    completed_at,
                    match_payload_json)
                VALUES (
                    @tournament_id,
                    @match_id,
                    @bracket_side,
                    @bracket_round,
                    @sequence,
                    @team_a_name,
                    @team_b_name,
                    @winner_team_name,
                    @loser_team_name,
                    @completed_at,
                    CAST(@match_payload_json AS jsonb));
                """;

            insertCommand.Parameters.AddWithValue("tournament_id", match.TournamentId);
            insertCommand.Parameters.AddWithValue("match_id", match.MatchId);
            insertCommand.Parameters.AddWithValue("bracket_side", (int)match.Side);
            insertCommand.Parameters.AddWithValue("bracket_round", match.Round);
            insertCommand.Parameters.AddWithValue("sequence", match.Sequence);
            insertCommand.Parameters.AddWithValue("team_a_name", match.TeamAName);
            insertCommand.Parameters.AddWithValue("team_b_name", match.TeamBName);
            insertCommand.Parameters.AddWithValue("winner_team_name", match.WinnerTeamName);
            insertCommand.Parameters.AddWithValue("loser_team_name", match.LoserTeamName);
            insertCommand.Parameters.AddWithValue("completed_at", match.CompletedAt.HasValue ? match.CompletedAt.Value : DBNull.Value);
            insertCommand.Parameters.AddWithValue(
                "match_payload_json",
                JsonSerializer.Serialize(
                    new
                    {
                        match.TournamentId,
                        match.MatchId,
                        Side = match.Side.ToString(),
                        match.Round,
                        match.Sequence,
                        match.TeamAName,
                        match.TeamBName,
                        match.WinnerTeamName,
                        match.LoserTeamName,
                        match.CompletedAt
                    }));

            insertCommand.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public void SaveBettorStandings(Guid tournamentId, IEnumerable<TournamentBettorStandingEntry> standings)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament id must be a non-empty GUID.", nameof(tournamentId));
        }

        ArgumentNullException.ThrowIfNull(standings);

        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();

        using var transaction = connection.BeginTransaction();

        using (var deleteCommand = connection.CreateCommand())
        {
            deleteCommand.Transaction = transaction;
            deleteCommand.CommandText = "DELETE FROM tournament_bettor_standings WHERE tournament_id = @tournament_id;";
            deleteCommand.Parameters.AddWithValue("tournament_id", tournamentId);
            deleteCommand.ExecuteNonQuery();
        }

        foreach (var standing in standings)
        {
            using var insertCommand = connection.CreateCommand();
            insertCommand.Transaction = transaction;
            insertCommand.CommandText = """
                INSERT INTO tournament_bettor_standings (
                    tournament_id,
                    spectator_id,
                    username,
                    final_balance,
                    rank)
                VALUES (
                    @tournament_id,
                    @spectator_id,
                    @username,
                    @final_balance,
                    @rank);
                """;

            insertCommand.Parameters.AddWithValue("tournament_id", standing.TournamentId);
            insertCommand.Parameters.AddWithValue("spectator_id", standing.SpectatorId);
            insertCommand.Parameters.AddWithValue("username", standing.Username);
            insertCommand.Parameters.AddWithValue("final_balance", standing.FinalBalance);
            insertCommand.Parameters.AddWithValue("rank", standing.Rank);

            insertCommand.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public IReadOnlyList<TournamentMatchEntry> GetMatchDetails(Guid tournamentId)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament id must be a non-empty GUID.", nameof(tournamentId));
        }

        var entries = new List<TournamentMatchEntry>();

        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT
                match_id,
                bracket_side,
                bracket_round,
                sequence,
                team_a_name,
                team_b_name,
                winner_team_name,
                loser_team_name,
                completed_at
            FROM tournament_match_history
            WHERE tournament_id = @tournament_id
            ORDER BY sequence;
            """;
        command.Parameters.AddWithValue("tournament_id", tournamentId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            entries.Add(
                new TournamentMatchEntry(
                    tournamentId,
                    reader.GetString(0),
                    (Arena.Core.Tournaments.BracketSide)reader.GetInt32(1),
                    reader.GetInt32(2),
                    reader.GetInt32(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    reader.GetString(6),
                    reader.GetString(7),
                    reader.IsDBNull(8) ? null : reader.GetFieldValue<DateTimeOffset>(8)));
        }

        return entries;
    }

    public IReadOnlyList<TournamentBettorStandingEntry> GetBettorStandings(Guid tournamentId)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament id must be a non-empty GUID.", nameof(tournamentId));
        }

        var entries = new List<TournamentBettorStandingEntry>();

        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT
                spectator_id,
                username,
                final_balance,
                rank
            FROM tournament_bettor_standings
            WHERE tournament_id = @tournament_id
            ORDER BY rank;
            """;
        command.Parameters.AddWithValue("tournament_id", tournamentId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            entries.Add(
                new TournamentBettorStandingEntry(
                    tournamentId,
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.GetInt32(2),
                    reader.GetInt32(3)));
        }

        return entries;
    }

    public void UpsertUsers(IEnumerable<PersistedUserEntry> users)
    {
        ArgumentNullException.ThrowIfNull(users);

        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();

        using var transaction = connection.BeginTransaction();

        foreach (var user in users)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO users (
                    user_id,
                    username,
                    total_bettor_score,
                    last_seen_at)
                VALUES (
                    @user_id,
                    @username,
                    @total_bettor_score,
                    @last_seen_at)
                ON CONFLICT (user_id) DO UPDATE SET
                    username = EXCLUDED.username,
                    total_bettor_score = EXCLUDED.total_bettor_score,
                    last_seen_at = EXCLUDED.last_seen_at;
                """;

            command.Parameters.AddWithValue("user_id", user.UserId);
            command.Parameters.AddWithValue("username", user.Username);
            command.Parameters.AddWithValue("total_bettor_score", user.TotalBettorScore);
            command.Parameters.AddWithValue("last_seen_at", user.LastSeenAt);
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public void SaveTournamentUsers(Guid tournamentId, IEnumerable<Guid> userIds)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament id must be a non-empty GUID.", nameof(tournamentId));
        }

        ArgumentNullException.ThrowIfNull(userIds);

        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();

        using var transaction = connection.BeginTransaction();

        using (var deleteCommand = connection.CreateCommand())
        {
            deleteCommand.Transaction = transaction;
            deleteCommand.CommandText = "DELETE FROM tournament_users WHERE tournament_id = @tournament_id;";
            deleteCommand.Parameters.AddWithValue("tournament_id", tournamentId);
            deleteCommand.ExecuteNonQuery();
        }

        foreach (var userId in userIds.Where(userId => userId != Guid.Empty).Distinct())
        {
            using var insertCommand = connection.CreateCommand();
            insertCommand.Transaction = transaction;
            insertCommand.CommandText = """
                INSERT INTO tournament_users (
                    tournament_id,
                    user_id)
                VALUES (
                    @tournament_id,
                    @user_id)
                ON CONFLICT (tournament_id, user_id) DO NOTHING;
                """;

            insertCommand.Parameters.AddWithValue("tournament_id", tournamentId);
            insertCommand.Parameters.AddWithValue("user_id", userId);
            insertCommand.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public IReadOnlyList<PersistedUserEntry> GetTournamentUsers(Guid tournamentId)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament id must be a non-empty GUID.", nameof(tournamentId));
        }

        var users = new List<PersistedUserEntry>();

        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT
                user.user_id,
                user.username,
                user.total_bettor_score,
                user.last_seen_at
            FROM tournament_users mapping
            INNER JOIN users user
                ON user.user_id = mapping.user_id
            WHERE mapping.tournament_id = @tournament_id
            ORDER BY user.username;
            """;
        command.Parameters.AddWithValue("tournament_id", tournamentId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            users.Add(
                new PersistedUserEntry(
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.GetInt32(2),
                    reader.GetFieldValue<DateTimeOffset>(3)));
        }

        return users;
    }
}
