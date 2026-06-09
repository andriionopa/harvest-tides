use axum::extract::State;
use axum::Json;
use chrono::Utc;
use serde_json::{json, Value};

use crate::state::AppState;

pub async fn get_trends(State(state): State<AppState>) -> Json<Value> {
    let now = Utc::now();
    let (active, start, end) = state.config.active_trend(now);
    let (next, next_start, _) = state.config.active_trend(end);

    Json(json!({
        "multiplier": state.config.trends.multiplier,
        "active": {
            "id": active.id,
            "name_uk": active.name_uk,
            "product_id": active.product_id,
            "started_at": start,
            "ends_at": end,
            "seconds_remaining": (end - now).num_seconds().max(0),
        },
        "next": {
            "id": next.id,
            "name_uk": next.name_uk,
            "product_id": next.product_id,
            "starts_at": next_start,
        },
    }))
}
