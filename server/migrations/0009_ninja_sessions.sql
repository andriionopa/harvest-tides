CREATE TABLE ninja_sessions (
    id          UUID        PRIMARY KEY,
    player_id   UUID        NOT NULL REFERENCES players(id) ON DELETE CASCADE,
    seed        BIGINT      NOT NULL,
    consumed    BOOLEAN     NOT NULL DEFAULT FALSE,
    created_at  TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE INDEX ninja_sessions_player_idx ON ninja_sessions (player_id);
