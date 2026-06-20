use axum::extract::State;
use axum::Json;
use chrono::{DateTime, Duration, Utc};
use serde::{Deserialize, Serialize};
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
    pub brand_set_at: Option<DateTime<Utc>>,
}

pub async fn fetch_player(pool: &sqlx::PgPool, player_id: Uuid) -> Result<Player, ApiError> {
    let player = sqlx::query_as::<_, Player>(
        "SELECT id, coins, leaves, lifetime_leaves, parts, plots_owned, company_level, puzzle_level, brand_name, brand_set_at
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

#[derive(Debug, Deserialize)]
pub struct SetBrandRequest {
    pub brand_name: String,
}

pub async fn set_brand(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<SetBrandRequest>,
) -> Result<Json<Player>, ApiError> {
    let name = req.brand_name.trim();
    let len = name.chars().count();
    if !(3..=24).contains(&len) {
        return Err(ApiError::BadRequest("назва бренду має бути від 3 до 24 символів".into()));
    }
    if !name.chars().all(|c| c.is_alphanumeric() || c == ' ' || c == '-' || c == '\'') {
        return Err(ApiError::BadRequest(
            "дозволені лише літери, цифри, пробіли, дефіс та апостроф".into(),
        ));
    }

    let mut tx = state.pool.begin().await?;

    let (current_name, set_at, leaves): (Option<String>, Option<DateTime<Utc>>, i64) =
        sqlx::query_as("SELECT brand_name, brand_set_at, leaves FROM players WHERE id = $1 FOR UPDATE")
            .bind(auth.player_id)
            .fetch_one(&mut *tx)
            .await?;

    let now = Utc::now();
    if current_name.is_none() {
        sqlx::query(
            "UPDATE players SET brand_name = $1, brand_set_at = $2, updated_at = now() WHERE id = $3",
        )
        .bind(name)
        .bind(now)
        .bind(auth.player_id)
        .execute(&mut *tx)
        .await?;
    } else {
        if current_name.as_deref() == Some(name) {
            return Err(ApiError::BadRequest("це вже назва вашого бренду".into()));
        }
        let cooldown = Duration::days(state.config.brand.rename_cooldown_days as i64);
        if let Some(unlock) = set_at.map(|t| t + cooldown) {
            if now < unlock {
                let days = (unlock - now).num_days() + 1;
                return Err(ApiError::BadRequest(format!(
                    "бренд можна змінити лише раз на {} днів — зачекайте ще {} дн.",
                    state.config.brand.rename_cooldown_days, days
                )));
            }
        }
        let cost = state.config.brand.rename_cost_leaves as i64;
        if leaves < cost {
            return Err(ApiError::BadRequest(format!(
                "щоб змінити назву, потрібно {} листя репутації",
                cost
            )));
        }
        sqlx::query(
            "UPDATE players SET brand_name = $1, brand_set_at = $2, leaves = leaves - $3, updated_at = now() WHERE id = $4",
        )
        .bind(name)
        .bind(now)
        .bind(cost)
        .bind(auth.player_id)
        .execute(&mut *tx)
        .await?;
    }

    tx.commit().await?;

    let player = fetch_player(&state.pool, auth.player_id).await?;
    tracing::info!(player_id = %auth.player_id, brand = name, "встановлено бренд");
    Ok(Json(player))
}
