use axum::extract::State;
use axum::Json;
use serde::Deserialize;
use serde_json::{json, Value};
use uuid::Uuid;

use crate::auth::AuthPlayer;
use crate::error::ApiError;
use crate::farm::lock_player;
use crate::player::fetch_player;
use crate::state::AppState;

pub async fn region_owned(
    executor: impl sqlx::PgExecutor<'_>,
    config: &crate::config::GameConfig,
    player_id: Uuid,
    region_id: &str,
) -> Result<bool, ApiError> {
    let Some(region) = config.region(region_id) else { return Ok(false) };
    if region.unlock_cost_leaves == 0 {
        return Ok(true);
    }
    let row: Option<i32> = sqlx::query_scalar(
        "SELECT 1 FROM player_regions WHERE player_id = $1 AND region_id = $2",
    )
    .bind(player_id)
    .bind(region_id)
    .fetch_optional(executor)
    .await?;
    Ok(row.is_some())
}

pub async fn get_regions(
    auth: AuthPlayer,
    State(state): State<AppState>,
) -> Result<Json<Value>, ApiError> {
    let owned_rows: Vec<String> =
        sqlx::query_scalar("SELECT region_id FROM player_regions WHERE player_id = $1")
            .bind(auth.player_id)
            .fetch_all(&state.pool)
            .await?;

    let regions: Vec<Value> = state
        .config
        .regions
        .regions
        .iter()
        .map(|r| {
            let owned = r.unlock_cost_leaves == 0 || owned_rows.contains(&r.id);
            json!({
                "region_id": r.id,
                "name_uk": r.name_uk,
                "unlock_cost_leaves": r.unlock_cost_leaves,
                "crops": r.crops,
                "owned": owned,
            })
        })
        .collect();

    Ok(Json(json!({ "regions": regions })))
}

#[derive(Debug, Deserialize)]
pub struct UnlockRegionRequest {
    pub region_id: String,
}

pub async fn unlock_region(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<UnlockRegionRequest>,
) -> Result<Json<Value>, ApiError> {
    let region = state
        .config
        .region(&req.region_id)
        .ok_or_else(|| ApiError::BadRequest(format!("невідомий регіон '{}'", req.region_id)))?;
    if region.unlock_cost_leaves == 0 {
        return Err(ApiError::BadRequest(format!("'{}' відкритий від початку", region.name_uk)));
    }

    let mut tx = state.pool.begin().await?;
    let player = lock_player(&mut tx, auth.player_id).await?;

    if region_owned(&mut *tx, &state.config, auth.player_id, &region.id).await? {
        return Err(ApiError::BadRequest(format!("'{}' вже відкритий", region.name_uk)));
    }

    let cost = region.unlock_cost_leaves as i64;
    if cost > player.leaves {
        return Err(ApiError::BadRequest(format!(
            "не вистачає листя: '{}' коштує {}, у вас {}",
            region.name_uk, cost, player.leaves
        )));
    }

    let inserted = sqlx::query(
        "INSERT INTO player_regions (player_id, region_id) VALUES ($1, $2)
         ON CONFLICT DO NOTHING",
    )
    .bind(auth.player_id)
    .bind(&region.id)
    .execute(&mut *tx)
    .await?;
    if inserted.rows_affected() == 0 {
        return Err(ApiError::BadRequest(format!("'{}' вже відкритий", region.name_uk)));
    }

    sqlx::query("UPDATE players SET leaves = leaves - $1, updated_at = now() WHERE id = $2")
        .bind(cost)
        .bind(auth.player_id)
        .execute(&mut *tx)
        .await?;

    tx.commit().await?;

    let player = fetch_player(&state.pool, auth.player_id).await?;
    tracing::info!(player_id = %auth.player_id, region = %region.id, cost, "відкрито регіон");

    Ok(Json(json!({
        "player": player,
        "region_id": region.id,
        "cost_leaves": cost,
    })))
}
