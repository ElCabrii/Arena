-- Phase 5 initial PostgreSQL schema baseline.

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
