use axum::extract::State;
use axum::Json;
use serde::Serialize;
use uuid::Uuid;

use crate::auth::AuthPlayer;
use crate::error::ApiError;
use crate::state::AppState;

#[derive(Debug, Serialize, sqlx::FromRow)]
pub struct Player {
    pub id: Uuid,
    pub coins: i64,
    pub leaves: i64,
    pub lifetime_leaves: i64,
    pub parts: i32,
    pub plots_owned: i32,
    pub company_level: i32,
    pub puzzle_level: i32,
    pub brand_name: Option<String>,
}

pub async fn fetch_player(pool: &sqlx::PgPool, player_id: Uuid) -> Result<Player, ApiError> {
    let player = sqlx::query_as::<_, Player>(
        "SELECT id, coins, leaves, lifetime_leaves, parts, plots_owned, company_level, puzzle_level, brand_name
         FROM players WHERE id = $1",
    )
    .bind(player_id)
    .fetch_one(pool)
    .await?;
    Ok(player)
}

pub async fn get_me(
    auth: AuthPlayer,
    State(state): State<AppState>,
) -> Result<Json<Player>, ApiError> {
    let player = fetch_player(&state.pool, auth.player_id).await?;
    Ok(Json(player))
}
