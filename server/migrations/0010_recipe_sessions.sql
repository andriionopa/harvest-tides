CREATE TABLE recipe_sessions (
    id          UUID        PRIMARY KEY,
    player_id   UUID        NOT NULL REFERENCES players(id) ON DELETE CASCADE,
    seed        BIGINT      NOT NULL,
    consumed    BOOLEAN     NOT NULL DEFAULT FALSE,
    created_at  TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE INDEX recipe_sessions_player_idx ON recipe_sessions (player_id);
