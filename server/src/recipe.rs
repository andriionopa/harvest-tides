use axum::extract::State;
use axum::Json;
use chrono::{DateTime, Duration, Utc};
use serde::Deserialize;
use serde_json::{json, Value};
use uuid::Uuid;

use crate::auth::AuthPlayer;
use crate::error::ApiError;
use crate::farm::lock_player;
use crate::player::fetch_player;
use crate::recipe_engine;
use crate::state::AppState;

pub async fn start(
    auth: AuthPlayer,
    State(state): State<AppState>,
) -> Result<Json<Value>, ApiError> {
    let seed = (rand::random::<u64>() >> 1) as i64;
    let session_id = Uuid::new_v4();
    let recipe = recipe_engine::generate(&state.config, seed as u64);

    sqlx::query("INSERT INTO recipe_sessions (id, player_id, seed) VALUES ($1, $2, $3)")
        .bind(session_id)
        .bind(auth.player_id)
        .bind(seed)
        .execute(&state.pool)
        .await?;

    let goals: Vec<Value> =
        recipe.goals.iter().map(|g| json!({ "fruit": g.fruit, "amount": g.amount })).collect();
    Ok(Json(json!({
        "session_id": session_id,
        "seed": seed,
        "fruit_count": state.config.recipe.fruit_count,
        "goals": goals,
        "bag": recipe.bag,
    })))
}

#[derive(Debug, Deserialize)]
pub struct CompleteRecipeRequest {
    pub session_id: Uuid,
    pub collected: Vec<u32>,
}

#[derive(sqlx::FromRow)]
struct SessionRow {
    id: Uuid,
    seed: i64,
    consumed: bool,
    created_at: DateTime<Utc>,
}

pub async fn complete(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<CompleteRecipeRequest>,
) -> Result<Json<Value>, ApiError> {
    let cfg = &state.config.recipe;
    let mut tx = state.pool.begin().await?;

    let session = sqlx::query_as::<_, SessionRow>(
        "SELECT id, seed, consumed, created_at
         FROM recipe_sessions WHERE id = $1 AND player_id = $2 FOR UPDATE",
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
    if Utc::now() - session.created_at > Duration::seconds(cfg.session_ttl_secs) {
        return Err(ApiError::BadRequest("сесію прострочено".into()));
    }

    sqlx::query("UPDATE recipe_sessions SET consumed = TRUE WHERE id = $1")
        .bind(session.id)
        .execute(&mut *tx)
        .await?;

    let won = recipe_engine::score(&state.config, session.seed as u64, &req.collected)
        .map_err(|e| ApiError::BadRequest(e.into()))?;

    if !won {
        tx.commit().await?;
        let player = fetch_player(&state.pool, auth.player_id).await?;
        return Ok(Json(json!({ "won": false, "player": player, "coins_gained": 0 })));
    }

    lock_player(&mut tx, auth.player_id).await?;
    sqlx::query("UPDATE players SET coins = coins + $1, updated_at = now() WHERE id = $2")
        .bind(cfg.reward_coins)
        .bind(auth.player_id)
        .execute(&mut *tx)
        .await?;
    tx.commit().await?;

    let player = fetch_player(&state.pool, auth.player_id).await?;
    tracing::info!(player_id = %auth.player_id, coins_gained = cfg.reward_coins, "рецепт зібрано");

    Ok(Json(json!({
        "won": true,
        "player": player,
        "coins_gained": cfg.reward_coins,
    })))
}
