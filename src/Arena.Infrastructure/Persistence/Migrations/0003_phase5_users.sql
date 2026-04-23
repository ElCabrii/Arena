-- Phase 5 user persistence for tournament participants.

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
