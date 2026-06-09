CREATE TABLE players (
    id            UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    coins         BIGINT      NOT NULL,
    leaves        BIGINT      NOT NULL,
    lifetime_leaves BIGINT    NOT NULL DEFAULT 0,
    parts         INT         NOT NULL,
    plots_owned   INT         NOT NULL,
    company_level INT         NOT NULL DEFAULT 1,
    brand_name    TEXT,
    created_at    TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at    TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE TABLE identities (
    id               UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    player_id        UUID NOT NULL REFERENCES players(id) ON DELETE CASCADE,
    provider         TEXT NOT NULL,
    provider_user_id TEXT NOT NULL,
    created_at       TIMESTAMPTZ NOT NULL DEFAULT now(),
    UNIQUE (provider, provider_user_id)
);

CREATE INDEX identities_player_id_idx ON identities(player_id);

CREATE TABLE sessions (
    token_hash  TEXT PRIMARY KEY,
    player_id   UUID NOT NULL REFERENCES players(id) ON DELETE CASCADE,
    created_at  TIMESTAMPTZ NOT NULL DEFAULT now(),
    expires_at  TIMESTAMPTZ NOT NULL
);

CREATE INDEX sessions_player_id_idx ON sessions(player_id);
