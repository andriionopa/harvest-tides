use axum::extract::State;
use axum::Json;
use chrono::{DateTime, Duration, Utc};
use serde::Deserialize;
use serde_json::{json, Value};

use crate::auth::AuthPlayer;
use crate::error::ApiError;
use crate::farm::lock_player;
use crate::state::AppState;

#[derive(Debug, sqlx::FromRow)]
struct CraftJob {
    machine_id: String,
    product_id: String,
    started_at: DateTime<Utc>,
    ready_at: DateTime<Utc>,
}

pub async fn get_jobs(
    auth: AuthPlayer,
    State(state): State<AppState>,
) -> Result<Json<Value>, ApiError> {
    let jobs = sqlx::query_as::<_, CraftJob>(
        "SELECT machine_id, product_id, started_at, ready_at FROM craft_jobs WHERE player_id = $1",
    )
    .bind(auth.player_id)
    .fetch_all(&state.pool)
    .await?;

    let now = Utc::now();
    let jobs: Vec<Value> = jobs
        .iter()
        .map(|j| {
            json!({
                "machine_id": j.machine_id,
                "product_id": j.product_id,
                "started_at": j.started_at,
                "ready_at": j.ready_at,
                "is_ready": now >= j.ready_at,
                "seconds_remaining": (j.ready_at - now).num_seconds().max(0),
            })
        })
        .collect();

    Ok(Json(json!({ "jobs": jobs })))
}

#[derive(Debug, Deserialize)]
pub struct StartCraftRequest {
    pub product_id: String,
}

pub async fn start_craft(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<StartCraftRequest>,
) -> Result<Json<Value>, ApiError> {
    let product = state
        .config
        .product(&req.product_id)
        .ok_or_else(|| ApiError::BadRequest(format!("невідомий продукт '{}'", req.product_id)))?;
    let machine = state
        .config
        .machine(&product.machine_id)
        .ok_or_else(|| ApiError::Internal(anyhow::anyhow!("машина з конфігу зникла")))?;

    let mut tx = state.pool.begin().await?;
    let player = lock_player(&mut tx, auth.player_id).await?;

    if product.unlock_company_level as i32 > player.company_level {
        return Err(ApiError::BadRequest(format!(
            "рецепт '{}' відкривається на рівні компанії {}",
            product.name_uk, product.unlock_company_level
        )));
    }

    let machine_level: Option<i32> = sqlx::query_scalar(
        "SELECT level FROM player_machines WHERE player_id = $1 AND machine_id = $2",
    )
    .bind(auth.player_id)
    .bind(&machine.id)
    .fetch_optional(&mut *tx)
    .await?;
    let machine_level = machine_level.ok_or_else(|| {
        ApiError::BadRequest(format!("спочатку збудуйте '{}'", machine.name_uk))
    })?;
    let level_config = machine
        .levels
        .iter()
        .find(|l| l.level as i32 == machine_level)
        .ok_or_else(|| ApiError::Internal(anyhow::anyhow!("рівень машини відсутній у конфігу")))?;

    let busy: Option<String> = sqlx::query_scalar(
        "SELECT product_id FROM craft_jobs WHERE player_id = $1 AND machine_id = $2",
    )
    .bind(auth.player_id)
    .bind(&machine.id)
    .fetch_optional(&mut *tx)
    .await?;
    if busy.is_some() {
        return Err(ApiError::BadRequest(format!("'{}' вже працює", machine.name_uk)));
    }

    for (crop_id, qty) in &product.inputs {
        let deducted = sqlx::query(
            "UPDATE inventory SET amount = amount - $3
             WHERE player_id = $1 AND item_id = $2 AND amount >= $3",
        )
        .bind(auth.player_id)
        .bind(crop_id)
        .bind(*qty as i64)
        .execute(&mut *tx)
        .await?;
        if deducted.rows_affected() == 0 {
            let name = state.config.crop(crop_id).map_or(crop_id.as_str(), |c| c.name_uk.as_str());
            return Err(ApiError::BadRequest(format!(
                "не вистачає '{}' на складі (потрібно {})",
                name, qty
            )));
        }
    }

    let craft_sec =
        (product.craft_time_sec as f64 * level_config.craft_time_multiplier).round() as i64;
    let ready_at = Utc::now() + Duration::seconds(craft_sec);

    sqlx::query(
        "INSERT INTO craft_jobs (player_id, machine_id, product_id, ready_at)
         VALUES ($1, $2, $3, $4)",
    )
    .bind(auth.player_id)
    .bind(&machine.id)
    .bind(&product.id)
    .bind(ready_at)
    .execute(&mut *tx)
    .await?;

    tx.commit().await?;
    tracing::info!(player_id = %auth.player_id, product = %product.id, craft_sec, "крафт запущено");

    Ok(Json(json!({
        "machine_id": machine.id,
        "product_id": product.id,
        "craft_time_sec": craft_sec,
        "ready_at": ready_at,
    })))
}

#[derive(Debug, Deserialize)]
pub struct CollectCraftRequest {
    pub machine_id: String,
}

pub async fn collect_craft(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<CollectCraftRequest>,
) -> Result<Json<Value>, ApiError> {
    let machine = state
        .config
        .machine(&req.machine_id)
        .ok_or_else(|| ApiError::BadRequest(format!("невідома машина '{}'", req.machine_id)))?;

    let mut tx = state.pool.begin().await?;
    lock_player(&mut tx, auth.player_id).await?;

    let job = sqlx::query_as::<_, CraftJob>(
        "SELECT machine_id, product_id, started_at, ready_at FROM craft_jobs
         WHERE player_id = $1 AND machine_id = $2",
    )
    .bind(auth.player_id)
    .bind(&machine.id)
    .fetch_optional(&mut *tx)
    .await?
    .ok_or_else(|| ApiError::BadRequest(format!("'{}' нічого не виробляє", machine.name_uk)))?;

    let now = Utc::now();
    if now < job.ready_at {
        return Err(ApiError::BadRequest(format!(
            "продукт ще не готовий: залишилось {} с",
            (job.ready_at - now).num_seconds() + 1
        )));
    }

    let machine_level: i32 = sqlx::query_scalar(
        "SELECT level FROM player_machines WHERE player_id = $1 AND machine_id = $2",
    )
    .bind(auth.player_id)
    .bind(&machine.id)
    .fetch_one(&mut *tx)
    .await?;
    let premium_chance = machine
        .levels
        .iter()
        .find(|l| l.level as i32 == machine_level)
        .map_or(0.0, |l| l.premium_chance);
    let premium = rand::random::<f64>() < premium_chance;

    sqlx::query("DELETE FROM craft_jobs WHERE player_id = $1 AND machine_id = $2")
        .bind(auth.player_id)
        .bind(&machine.id)
        .execute(&mut *tx)
        .await?;

    let item_id = if premium {
        format!("premium:{}", job.product_id)
    } else {
        job.product_id.clone()
    };
    let new_amount: i64 = sqlx::query_scalar(
        "INSERT INTO inventory (player_id, item_id, amount) VALUES ($1, $2, 1)
         ON CONFLICT (player_id, item_id) DO UPDATE SET amount = inventory.amount + 1
         RETURNING amount",
    )
    .bind(auth.player_id)
    .bind(&item_id)
    .fetch_one(&mut *tx)
    .await?;

    tx.commit().await?;
    tracing::info!(player_id = %auth.player_id, product = %job.product_id, premium, "крафт зібрано");

    Ok(Json(json!({
        "machine_id": machine.id,
        "product_id": job.product_id,
        "premium": premium,
        "item_id": item_id,
        "inventory_amount": new_amount,
    })))
}
