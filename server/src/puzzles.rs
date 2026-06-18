use axum::extract::State;
use axum::Json;
use chrono::{DateTime, Duration, Utc};
use serde::Deserialize;
use serde_json::{json, Value};
use sqlx::types::Json as SqlxJson;
use uuid::Uuid;

use crate::auth::AuthPlayer;
use crate::error::ApiError;
use crate::farm::lock_player;
use crate::player::fetch_player;
use crate::puzzle_engine::{self, Goal, SwapMove};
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
pub struct StartPuzzleRequest {
    pub level: i32,
}

pub async fn start(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<StartPuzzleRequest>,
) -> Result<Json<Value>, ApiError> {
    if req.level < 1 {
        return Err(ApiError::BadRequest("некоректний номер рівня".into()));
    }
    let player = fetch_player(&state.pool, auth.player_id).await?;
    if req.level > player.puzzle_level + 1 {
        return Err(ApiError::BadRequest(format!(
            "спочатку пройдіть рівень {}",
            player.puzzle_level + 1
        )));
    }

    let seed = (rand::random::<u64>() >> 1) as i64;
    let spec = puzzle_engine::generate_level(&state.config, req.level as u32, seed as u64);
    let session_id = Uuid::new_v4();

    sqlx::query(
        "INSERT INTO puzzle_sessions (id, player_id, level, seed, goals, move_limit)
         VALUES ($1, $2, $3, $4, $5, $6)",
    )
    .bind(session_id)
    .bind(auth.player_id)
    .bind(req.level)
    .bind(seed)
    .bind(SqlxJson(&spec.goals))
    .bind(spec.move_limit as i32)
    .execute(&state.pool)
    .await?;

    let goals: Vec<Value> =
        spec.goals.iter().map(|g| json!({ "fruit": g.fruit, "amount": g.amount })).collect();
    Ok(Json(json!({
        "session_id": session_id,
        "seed": seed,
        "level": req.level,
        "move_limit": spec.move_limit,
        "goals": goals,
    })))
}

#[derive(Debug, Deserialize)]
pub struct MoveDto {
    pub ax: u32,
    pub ay: u32,
    pub bx: u32,
    pub by: u32,
}

#[derive(Debug, Deserialize)]
pub struct CompletePuzzleRequest {
    pub session_id: Uuid,
    pub moves: Vec<MoveDto>,
}

#[derive(sqlx::FromRow)]
struct SessionRow {
    id: Uuid,
    level: i32,
    seed: i64,
    goals: SqlxJson<Vec<Goal>>,
    move_limit: i32,
    consumed: bool,
    created_at: DateTime<Utc>,
}

pub async fn complete(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<CompletePuzzleRequest>,
) -> Result<Json<Value>, ApiError> {
    let mut tx = state.pool.begin().await?;

    let session = sqlx::query_as::<_, SessionRow>(
        "SELECT id, level, seed, goals, move_limit, consumed, created_at
         FROM puzzle_sessions WHERE id = $1 AND player_id = $2 FOR UPDATE",
    )
    .bind(req.session_id)
    .bind(auth.player_id)
    .fetch_optional(&mut *tx)
    .await?;

    let Some(session) = session else {
        return Err(ApiError::BadRequest("сесію не знайдено".into()));
    };
    if session.consumed {
        return Err(ApiError::BadRequest("цю партію вже завершено".into()));
    }
    if Utc::now() - session.created_at > Duration::seconds(state.config.puzzles.session_ttl_secs) {
        return Err(ApiError::BadRequest("сесію прострочено".into()));
    }

    sqlx::query("UPDATE puzzle_sessions SET consumed = TRUE WHERE id = $1")
        .bind(session.id)
        .execute(&mut *tx)
        .await?;

    let moves: Vec<SwapMove> = req
        .moves
        .iter()
        .map(|m| SwapMove { ax: m.ax, ay: m.ay, bx: m.bx, by: m.by })
        .collect();
    let outcome = puzzle_engine::replay(
        &state.config,
        session.seed as u64,
        &session.goals.0,
        session.move_limit as u32,
        &moves,
    )
    .map_err(|e| ApiError::BadRequest(e.into()))?;

    if !outcome.won {
        tx.commit().await?;
        let player = fetch_player(&state.pool, auth.player_id).await?;
        return Ok(Json(json!({
            "won": false,
            "player": player,
            "level": session.level,
            "stars": 0,
            "is_first_completion": false,
            "coins_gained": 0,
            "drops": [],
        })));
    }

    let player = lock_player(&mut tx, auth.player_id).await?;
    let is_first_completion = session.level == player.puzzle_level + 1;

    let full_coins = state
        .config
        .puzzle_coins(session.level as u32, outcome.stars)
        .ok_or_else(|| ApiError::Internal(anyhow::anyhow!("формула нагороди без множника зірок")))?;
    let coins_gained = if is_first_completion {
        full_coins
    } else {
        full_coins / REPLAY_REWARD_DIVISOR
    };

    let mut seed_drops: Vec<(String, i64)> = Vec::new();
    let mut parts_gained: i64 = 0;
    if is_first_completion {
        if let Some(table) = state.config.drop_table_for(session.level as u32) {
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
    .bind(session.level)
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
        player_id = %auth.player_id, level = session.level, stars = outcome.stars,
        coins_gained, is_first_completion, "головоломку пройдено"
    );

    Ok(Json(json!({
        "won": true,
        "player": player,
        "level": session.level,
        "stars": outcome.stars,
        "is_first_completion": is_first_completion,
        "coins_gained": coins_gained,
        "drops": drops,
    })))
}
