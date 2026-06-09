CREATE TABLE fair_contributions (
    player_id   UUID   NOT NULL REFERENCES players(id) ON DELETE CASCADE,
    fair_period BIGINT NOT NULL,
    points      BIGINT NOT NULL DEFAULT 0,
    claimed     BOOLEAN NOT NULL DEFAULT FALSE,
    PRIMARY KEY (player_id, fair_period)
);

CREATE INDEX fair_contributions_period_points_idx
    ON fair_contributions (fair_period, points DESC);
