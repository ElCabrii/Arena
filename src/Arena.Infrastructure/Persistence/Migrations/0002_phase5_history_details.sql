-- Phase 5 detail persistence tables for bracket matches and bettor standings.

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
