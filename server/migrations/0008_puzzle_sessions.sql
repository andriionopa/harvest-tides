CREATE TABLE puzzle_sessions (
    id          UUID        PRIMARY KEY,
    player_id   UUID        NOT NULL REFERENCES players(id) ON DELETE CASCADE,
    level       INT         NOT NULL,
    seed        BIGINT      NOT NULL,
    goals       JSONB       NOT NULL,
    move_limit  INT         NOT NULL,
    consumed    BOOLEAN     NOT NULL DEFAULT FALSE,
    created_at  TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE INDEX puzzle_sessions_player_idx ON puzzle_sessions (player_id);
