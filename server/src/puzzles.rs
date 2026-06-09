use axum::extract::State;
use axum::Json;
use serde::Deserialize;
use serde_json::{json, Value};

use crate::auth::AuthPlayer;
use crate::error::ApiError;
use crate::farm::lock_player;
use crate::player::fetch_player;
use crate::state::AppState;

const REPLAY_REWARD_DIVISOR: i64 = 4;

pub async fn get_progress(
    auth: AuthPlayer,
    State(state): State<AppState>,
) -> Result<Json<Value>, ApiError> {
    let player = fetch_player(&state.pool, auth.player_id).await?;
    let next_level = player.puzzle_level as u32 + 1;
    Ok(Json(json!({
        "puzzle_level": player.puzzle_level,
        "next_level": next_level,
        "next_level_reward_coins": {
            "1_star": state.config.puzzle_coins(next_level, 1),
            "2_stars": state.config.puzzle_coins(next_level, 2),
            "3_stars": state.config.puzzle_coins(next_level, 3),
        },
    })))
}

#[derive(Debug, Deserialize)]
pub struct CompletePuzzleRequest {
    pub level: i32,
    pub stars: u8,
}

pub async fn complete(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<CompletePuzzleRequest>,
) -> Result<Json<Value>, ApiError> {
    if !(1..=3).contains(&req.stars) {
        return Err(ApiError::BadRequest("зірок має бути від 1 до 3".into()));
    }
    if req.level < 1 {
        return Err(ApiError::BadRequest("некоректний номер рівня".into()));
    }

    let mut tx = state.pool.begin().await?;
    let player = lock_player(&mut tx, auth.player_id).await?;

    if req.level > player.puzzle_level + 1 {
        return Err(ApiError::BadRequest(format!(
            "спочатку пройдіть рівень {}",
            player.puzzle_level + 1
        )));
    }
    let is_first_completion = req.level == player.puzzle_level + 1;

    let full_coins = state
        .config
        .puzzle_coins(req.level as u32, req.stars)
        .ok_or_else(|| ApiError::Internal(anyhow::anyhow!("формула нагороди без множника зірок")))?;
    let coins_gained = if is_first_completion {
        full_coins
    } else {
        full_coins / REPLAY_REWARD_DIVISOR
    };

    let mut seed_drops: Vec<(String, i64)> = Vec::new();
    let mut parts_gained: i64 = 0;
    if is_first_completion {
        if let Some(table) = state.config.drop_table_for(req.level as u32) {
            for drop in &table.drops {
                if rand::random::<f64>() < drop.chance {
                    if drop.item == "parts" {
                        parts_gained += drop.amount as i64;
                    } else {
                        seed_drops.push((drop.item.clone(), drop.amount as i64));
                    }
                }
            }
        }
    }

    sqlx::query(
        "UPDATE players
         SET coins = coins + $1, parts = parts + $2,
             puzzle_level = GREATEST(puzzle_level, $3), updated_at = now()
         WHERE id = $4",
    )
    .bind(coins_gained)
    .bind(parts_gained)
    .bind(req.level)
    .bind(auth.player_id)
    .execute(&mut *tx)
    .await?;

    for (item_id, amount) in &seed_drops {
        sqlx::query(
            "INSERT INTO inventory (player_id, item_id, amount) VALUES ($1, $2, $3)
             ON CONFLICT (player_id, item_id) DO UPDATE SET amount = inventory.amount + EXCLUDED.amount",
        )
        .bind(auth.player_id)
        .bind(item_id)
        .bind(amount)
        .execute(&mut *tx)
        .await?;
    }

    tx.commit().await?;

    let player = fetch_player(&state.pool, auth.player_id).await?;
    let mut drops: Vec<Value> =
        seed_drops.iter().map(|(item, amount)| json!({ "item": item, "amount": amount })).collect();
    if parts_gained > 0 {
        drops.push(json!({ "item": "parts", "amount": parts_gained }));
    }
    tracing::info!(
        player_id = %auth.player_id, level = req.level, stars = req.stars,
        coins_gained, is_first_completion, "головоломку пройдено"
    );

    Ok(Json(json!({
        "player": player,
        "level": req.level,
        "stars": req.stars,
        "is_first_completion": is_first_completion,
        "coins_gained": coins_gained,
        "drops": drops,
    })))
}
