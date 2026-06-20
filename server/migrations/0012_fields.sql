DROP TABLE plantings;

CREATE TABLE plantings (
    player_id  UUID NOT NULL REFERENCES players(id) ON DELETE CASCADE,
    field_id   TEXT NOT NULL,
    bed_index  INT  NOT NULL,
    crop_id    TEXT NOT NULL,
    planted_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (player_id, field_id, bed_index)
);

CREATE TABLE player_fields (
    player_id   UUID NOT NULL REFERENCES players(id) ON DELETE CASCADE,
    field_id    TEXT NOT NULL,
    unlocked_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (player_id, field_id)
);
