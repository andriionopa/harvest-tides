CREATE TABLE plantings (
    player_id  UUID NOT NULL REFERENCES players(id) ON DELETE CASCADE,
    plot_index INT  NOT NULL,
    crop_id    TEXT NOT NULL,
    planted_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (player_id, plot_index)
);

CREATE TABLE inventory (
    player_id UUID   NOT NULL REFERENCES players(id) ON DELETE CASCADE,
    item_id   TEXT   NOT NULL,
    amount    BIGINT NOT NULL CHECK (amount >= 0),
    PRIMARY KEY (player_id, item_id)
);
