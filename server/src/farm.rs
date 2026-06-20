use std::collections::HashMap;

use axum::extract::State;
use axum::Json;
use chrono::{DateTime, Duration, Utc};
use serde::Deserialize;
use serde_json::{json, Value};
use sqlx::{Postgres, Transaction};
use uuid::Uuid;

use crate::auth::AuthPlayer;
use crate::error::ApiError;
use crate::player::{fetch_player, Player};
use crate::state::AppState;

#[derive(Debug, sqlx::FromRow)]
struct Planting {
    field_id: String,
    bed_index: i32,
    crop_id: String,
    planted_at: DateTime<Utc>,
}

pub async fn lock_player(
    tx: &mut Transaction<'_, Postgres>,
    player_id: Uuid,
) -> Result<Player, ApiError> {
    let player = sqlx::query_as::<_, Player>(
        "SELECT id, coins, leaves, lifetime_leaves, parts, plots_owned, company_level, puzzle_level, brand_name, brand_set_at
         FROM players WHERE id = $1 FOR UPDATE",
    )
    .bind(player_id)
    .fetch_one(&mut **tx)
    .await?;
    Ok(player)
}

pub async fn get_farm(
    auth: AuthPlayer,
    State(state): State<AppState>,
) -> Result<Json<Value>, ApiError> {
    let player = fetch_player(&state.pool, auth.player_id).await?;

    let plantings = sqlx::query_as::<_, Planting>(
        "SELECT field_id, bed_index, crop_id, planted_at FROM plantings WHERE player_id = $1",
    )
    .bind(auth.player_id)
    .fetch_all(&state.pool)
    .await?;

    let owned_fields: Vec<String> =
        sqlx::query_scalar("SELECT field_id FROM player_fields WHERE player_id = $1")
            .bind(auth.player_id)
            .fetch_all(&state.pool)
            .await?;

    let inventory: Vec<(String, i64)> =
        sqlx::query_as("SELECT item_id, amount FROM inventory WHERE player_id = $1 AND amount > 0")
            .bind(auth.player_id)
            .fetch_all(&state.pool)
            .await?;

    let now = Utc::now();
    let fields: Vec<Value> = state
        .config
        .fields
        .fields
        .iter()
        .map(|f| {
            let owned = f.unlock_cost_coins == 0 || owned_fields.contains(&f.id);
            let beds: Vec<Value> = if owned {
                (0..f.beds as i32)
                    .map(|bed| match plantings
                        .iter()
                        .find(|p| p.field_id == f.id && p.bed_index == bed)
                    {
                        Some(p) => {
                            let grow_sec =
                                state.config.crop(&p.crop_id).map_or(0, |c| c.grow_time_sec);
                            let ready_at = p.planted_at + Duration::seconds(grow_sec as i64);
                            json!({
                                "bed_index": bed,
                                "crop_id": p.crop_id,
                                "planted_at": p.planted_at,
                                "ready_at": ready_at,
                                "is_ready": now >= ready_at,
                                "seconds_remaining": (ready_at - now).num_seconds().max(0),
                            })
                        }
                        None => json!({ "bed_index": bed, "crop_id": null }),
                    })
                    .collect()
            } else {
                Vec::new()
            };
            json!({
                "field_id": f.id,
                "name_uk": f.name_uk,
                "crop_id": f.crop_id,
                "map_uv": f.map_uv,
                "beds_total": f.beds,
                "unlock_cost_coins": f.unlock_cost_coins,
                "unlock_company_level": f.unlock_company_level,
                "owned": owned,
                "beds": beds,
            })
        })
        .collect();

    Ok(Json(json!({
        "player": player,
        "fields": fields,
        "inventory": inventory.into_iter().collect::<HashMap<_, _>>(),
    })))
}

async fn field_owned(
    tx: &mut Transaction<'_, Postgres>,
    config: &crate::config::GameConfig,
    player_id: Uuid,
    field_id: &str,
) -> Result<bool, ApiError> {
    let Some(field) = config.field(field_id) else { return Ok(false) };
    if field.unlock_cost_coins == 0 {
        return Ok(true);
    }
    let row: Option<i32> =
        sqlx::query_scalar("SELECT 1 FROM player_fields WHERE player_id = $1 AND field_id = $2")
            .bind(player_id)
            .bind(field_id)
            .fetch_optional(&mut **tx)
            .await?;
    Ok(row.is_some())
}

#[derive(Debug, Deserialize)]
pub struct PlantRequest {
    pub field_id: String,
    pub bed_index: i32,
}

pub async fn plant(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<PlantRequest>,
) -> Result<Json<Value>, ApiError> {
    let field = state
        .config
        .field(&req.field_id)
        .ok_or_else(|| ApiError::BadRequest(format!("невідоме поле '{}'", req.field_id)))?;
    let crop = state
        .config
        .crop(&field.crop_id)
        .ok_or_else(|| ApiError::BadRequest(format!("культуру '{}' вилучено", field.crop_id)))?;

    let mut tx = state.pool.begin().await?;
    let player = lock_player(&mut tx, auth.player_id).await?;

    if !field_owned(&mut tx, &state.config, auth.player_id, &field.id).await? {
        return Err(ApiError::BadRequest(format!("поле '{}' ще не куплене", field.name_uk)));
    }
    if req.bed_index < 0 || req.bed_index >= field.beds as i32 {
        return Err(ApiError::BadRequest(format!("у полі '{}' немає такої грядки", field.name_uk)));
    }
    if crop.unlock_company_level as i32 > player.company_level {
        return Err(ApiError::BadRequest(format!(
            "культура '{}' відкривається на рівні компанії {}",
            crop.name_uk, crop.unlock_company_level
        )));
    }
    if let Some(region) = state.config.region_of_crop(&crop.id) {
        if !crate::regions::region_owned(&mut *tx, &state.config, auth.player_id, &region.id)
            .await?
        {
            return Err(ApiError::BadRequest(format!(
                "'{}' росте в регіоні '{}' — спочатку відкрийте його ({} листя)",
                crop.name_uk, region.name_uk, region.unlock_cost_leaves
            )));
        }
    }
    let seed_from_inventory = sqlx::query(
        "UPDATE inventory SET amount = amount - 1
         WHERE player_id = $1 AND item_id = $2 AND amount >= 1",
    )
    .bind(auth.player_id)
    .bind(format!("seed_{}", crop.id))
    .execute(&mut *tx)
    .await?
    .rows_affected()
        > 0;

    let seed_cost = if seed_from_inventory { 0 } else { crop.seed_cost_coins as i64 };
    if seed_cost > player.coins {
        return Err(ApiError::BadRequest(format!(
            "не вистачає монет: насіння коштує {}, у вас {}",
            seed_cost, player.coins
        )));
    }

    let inserted = sqlx::query(
        "INSERT INTO plantings (player_id, field_id, bed_index, crop_id) VALUES ($1, $2, $3, $4)
         ON CONFLICT DO NOTHING",
    )
    .bind(auth.player_id)
    .bind(&field.id)
    .bind(req.bed_index)
    .bind(&crop.id)
    .execute(&mut *tx)
    .await?;
    if inserted.rows_affected() == 0 {
        return Err(ApiError::BadRequest("ця грядка вже зайнята".into()));
    }

    sqlx::query("UPDATE players SET coins = coins - $1, updated_at = now() WHERE id = $2")
        .bind(seed_cost)
        .bind(auth.player_id)
        .execute(&mut *tx)
        .await?;

    tx.commit().await?;

    let player = fetch_player(&state.pool, auth.player_id).await?;
    let ready_at = Utc::now() + Duration::seconds(crop.grow_time_sec as i64);
    tracing::info!(player_id = %auth.player_id, crop = %crop.id, field = %field.id, bed = req.bed_index, "посаджено");

    Ok(Json(json!({
        "player": player,
        "field_id": field.id,
        "bed_index": req.bed_index,
        "crop_id": crop.id,
        "ready_at": ready_at,
        "grow_time_sec": crop.grow_time_sec,
        "seed_from_inventory": seed_from_inventory,
    })))
}

#[derive(Debug, Deserialize)]
pub struct HarvestRequest {
    pub field_id: String,
    pub bed_index: i32,
}

pub async fn harvest(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<HarvestRequest>,
) -> Result<Json<Value>, ApiError> {
    let mut tx = state.pool.begin().await?;
    lock_player(&mut tx, auth.player_id).await?;

    let planting = sqlx::query_as::<_, Planting>(
        "SELECT field_id, bed_index, crop_id, planted_at FROM plantings
         WHERE player_id = $1 AND field_id = $2 AND bed_index = $3",
    )
    .bind(auth.player_id)
    .bind(&req.field_id)
    .bind(req.bed_index)
    .fetch_optional(&mut *tx)
    .await?
    .ok_or_else(|| ApiError::BadRequest("на цій грядці нічого не росте".into()))?;

    let crop = state
        .config
        .crop(&planting.crop_id)
        .ok_or_else(|| ApiError::BadRequest(format!("культуру '{}' вилучено з гри", planting.crop_id)))?;

    let ready_at = planting.planted_at + Duration::seconds(crop.grow_time_sec as i64);
    let now = Utc::now();
    if now < ready_at {
        return Err(ApiError::BadRequest(format!(
            "'{}' ще не дозріло: залишилось {} с",
            crop.name_uk,
            (ready_at - now).num_seconds() + 1
        )));
    }

    sqlx::query("DELETE FROM plantings WHERE player_id = $1 AND field_id = $2 AND bed_index = $3")
        .bind(auth.player_id)
        .bind(&req.field_id)
        .bind(req.bed_index)
        .execute(&mut *tx)
        .await?;

    let new_amount: i64 = sqlx::query_scalar(
        "INSERT INTO inventory (player_id, item_id, amount) VALUES ($1, $2, $3)
         ON CONFLICT (player_id, item_id) DO UPDATE SET amount = inventory.amount + EXCLUDED.amount
         RETURNING amount",
    )
    .bind(auth.player_id)
    .bind(&crop.id)
    .bind(crop.yield_amount as i64)
    .fetch_one(&mut *tx)
    .await?;

    tx.commit().await?;
    tracing::info!(player_id = %auth.player_id, crop = %crop.id, gained = crop.yield_amount, "зібрано врожай");

    Ok(Json(json!({
        "field_id": req.field_id,
        "bed_index": req.bed_index,
        "crop_id": crop.id,
        "gained": crop.yield_amount,
        "inventory_amount": new_amount,
    })))
}

#[derive(Debug, Deserialize)]
pub struct SellRequest {
    pub item_id: String,
    pub amount: i64,
}

pub async fn sell(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<SellRequest>,
) -> Result<Json<Value>, ApiError> {
    if req.amount <= 0 {
        return Err(ApiError::BadRequest("кількість має бути більшою за 0".into()));
    }

    let (display_name, unit_coins, unit_leaves, trend_bonus) =
        if let Some(crop) = state.config.crop(&req.item_id) {
            (crop.name_uk.clone(), crop.raw_sell_price_coins as i64, 0i64, false)
        } else {
            let (product_id, premium) = match req.item_id.strip_prefix("premium:") {
                Some(id) => (id, true),
                None => (req.item_id.as_str(), false),
            };
            let product = state
                .config
                .product(product_id)
                .ok_or_else(|| ApiError::BadRequest(format!("невідомий товар '{}'", req.item_id)))?;
            let mut unit_coins = if premium {
                (product.sell_price_coins as f64 * state.config.products.premium_price_multiplier)
                    .floor() as i64
            } else {
                product.sell_price_coins as i64
            };
            let (active_trend, _, _) = state.config.active_trend(Utc::now());
            let trend_bonus = active_trend.product_id == product.id;
            if trend_bonus {
                unit_coins = (unit_coins as f64 * state.config.trends.multiplier).floor() as i64;
            }
            let name = if premium {
                format!("{} (преміум)", product.name_uk)
            } else {
                product.name_uk.clone()
            };
            (name, unit_coins, product.reputation_leaves as i64, trend_bonus)
        };

    let mut tx = state.pool.begin().await?;
    let player_before = lock_player(&mut tx, auth.player_id).await?;

    let updated = sqlx::query(
        "UPDATE inventory SET amount = amount - $3
         WHERE player_id = $1 AND item_id = $2 AND amount >= $3",
    )
    .bind(auth.player_id)
    .bind(&req.item_id)
    .bind(req.amount)
    .execute(&mut *tx)
    .await?;
    if updated.rows_affected() == 0 {
        return Err(ApiError::BadRequest(format!("недостатньо '{}' на складі", display_name)));
    }

    let coins_gained = unit_coins * req.amount;
    let leaves_gained = unit_leaves * req.amount;
    let new_lifetime: i64 = sqlx::query_scalar(
        "UPDATE players
         SET coins = coins + $1, leaves = leaves + $2, lifetime_leaves = lifetime_leaves + $2,
             updated_at = now()
         WHERE id = $3
         RETURNING lifetime_leaves",
    )
    .bind(coins_gained)
    .bind(leaves_gained)
    .bind(auth.player_id)
    .fetch_one(&mut *tx)
    .await?;

    let new_level = state.config.company_level_for(new_lifetime as u64) as i32;
    let level_up = new_level > player_before.company_level;
    if level_up {
        sqlx::query("UPDATE players SET company_level = $1 WHERE id = $2")
            .bind(new_level)
            .bind(auth.player_id)
            .execute(&mut *tx)
            .await?;
    }

    tx.commit().await?;

    let player = fetch_player(&state.pool, auth.player_id).await?;
    tracing::info!(
        player_id = %auth.player_id, item = %req.item_id, amount = req.amount,
        coins_gained, leaves_gained, level_up, "продано товар"
    );

    Ok(Json(json!({
        "player": player,
        "item_id": req.item_id,
        "amount_sold": req.amount,
        "coins_gained": coins_gained,
        "leaves_gained": leaves_gained,
        "trend_bonus": trend_bonus,
        "level_up": level_up,
        "company_level": new_level.max(player_before.company_level),
    })))
}

#[derive(Debug, Deserialize)]
pub struct BuyFieldRequest {
    pub field_id: String,
}

pub async fn buy_field(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<BuyFieldRequest>,
) -> Result<Json<Value>, ApiError> {
    let field = state
        .config
        .field(&req.field_id)
        .ok_or_else(|| ApiError::BadRequest(format!("невідоме поле '{}'", req.field_id)))?;
    if field.unlock_cost_coins == 0 {
        return Err(ApiError::BadRequest(format!("'{}' відкрите від початку", field.name_uk)));
    }

    let mut tx = state.pool.begin().await?;
    let player = lock_player(&mut tx, auth.player_id).await?;

    if field_owned(&mut tx, &state.config, auth.player_id, &field.id).await? {
        return Err(ApiError::BadRequest(format!("'{}' вже куплене", field.name_uk)));
    }
    if (field.unlock_company_level as i32) > player.company_level {
        return Err(ApiError::BadRequest(format!(
            "'{}' відкривається на рівні компанії {}",
            field.name_uk, field.unlock_company_level
        )));
    }

    let cost = field.unlock_cost_coins as i64;
    if cost > player.coins {
        return Err(ApiError::BadRequest(format!(
            "не вистачає монет: '{}' коштує {}, у вас {}",
            field.name_uk, cost, player.coins
        )));
    }

    sqlx::query(
        "INSERT INTO player_fields (player_id, field_id) VALUES ($1, $2) ON CONFLICT DO NOTHING",
    )
    .bind(auth.player_id)
    .bind(&field.id)
    .execute(&mut *tx)
    .await?;

    sqlx::query("UPDATE players SET coins = coins - $1, updated_at = now() WHERE id = $2")
        .bind(cost)
        .bind(auth.player_id)
        .execute(&mut *tx)
        .await?;

    tx.commit().await?;

    let player = fetch_player(&state.pool, auth.player_id).await?;
    tracing::info!(player_id = %auth.player_id, field = %field.id, cost, "куплено поле");

    Ok(Json(json!({
        "player": player,
        "field_id": field.id,
        "cost_coins": cost,
    })))
}
