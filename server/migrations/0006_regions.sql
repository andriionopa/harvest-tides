CREATE TABLE player_regions (
    player_id   UUID NOT NULL REFERENCES players(id) ON DELETE CASCADE,
    region_id   TEXT NOT NULL,
    unlocked_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (player_id, region_id)
);
