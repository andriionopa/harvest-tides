CREATE TABLE player_machines (
    player_id  UUID NOT NULL REFERENCES players(id) ON DELETE CASCADE,
    machine_id TEXT NOT NULL,
    level      INT  NOT NULL DEFAULT 1,
    built_at   TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (player_id, machine_id)
);
