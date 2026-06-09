CREATE TABLE craft_jobs (
    player_id  UUID NOT NULL REFERENCES players(id) ON DELETE CASCADE,
    machine_id TEXT NOT NULL,
    product_id TEXT NOT NULL,
    started_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    ready_at   TIMESTAMPTZ NOT NULL,
    PRIMARY KEY (player_id, machine_id)
);
