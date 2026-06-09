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

#[derive(Debug, sqlx::FromRow)]
struct PlayerMachine {
    machine_id: String,
    level: i32,
}

async fn fetch_machines(pool: &sqlx::PgPool, player_id: Uuid) -> Result<Vec<PlayerMachine>, ApiError> {
    let machines = sqlx::query_as::<_, PlayerMachine>(
        "SELECT machine_id, level FROM player_machines WHERE player_id = $1",
    )
    .bind(player_id)
    .fetch_all(pool)
    .await?;
    Ok(machines)
}

pub async fn get_machines(
    auth: AuthPlayer,
    State(state): State<AppState>,
) -> Result<Json<Value>, ApiError> {
    let player = fetch_player(&state.pool, auth.player_id).await?;
    let owned = fetch_machines(&state.pool, auth.player_id).await?;

    let machines: Vec<Value> = state
        .config
        .machines
        .machines
        .iter()
        .map(|m| {
            let owned_level = owned.iter().find(|o| o.machine_id == m.id).map(|o| o.level);
            json!({
                "machine_id": m.id,
                "name_uk": m.name_uk,
                "owned": owned_level.is_some(),
                "level": owned_level,
                "unlock_company_level": m.unlock_company_level,
                "build_cost_coins": m.build_cost_coins,
                "build_cost_parts": m.build_cost_parts,
            })
        })
        .collect();

    Ok(Json(json!({ "player": player, "machines": machines })))
}

#[derive(Debug, Deserialize)]
pub struct MachineRequest {
    pub machine_id: String,
}

pub async fn build_machine(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<MachineRequest>,
) -> Result<Json<Value>, ApiError> {
    let machine = state
        .config
        .machine(&req.machine_id)
        .ok_or_else(|| ApiError::BadRequest(format!("невідома машина '{}'", req.machine_id)))?;

    let mut tx = state.pool.begin().await?;
    let player = lock_player(&mut tx, auth.player_id).await?;

    let already_built: Option<i32> = sqlx::query_scalar(
        "SELECT level FROM player_machines WHERE player_id = $1 AND machine_id = $2",
    )
    .bind(auth.player_id)
    .bind(&machine.id)
    .fetch_optional(&mut *tx)
    .await?;
    if already_built.is_some() {
        return Err(ApiError::BadRequest(format!("'{}' вже збудовано", machine.name_uk)));
    }

    if machine.unlock_company_level as i32 > player.company_level {
        return Err(ApiError::BadRequest(format!(
            "'{}' відкривається на рівні компанії {}",
            machine.name_uk, machine.unlock_company_level
        )));
    }
    let cost_coins = machine.build_cost_coins as i64;
    let cost_parts = machine.build_cost_parts as i32;
    if cost_coins > player.coins {
        return Err(ApiError::BadRequest(format!(
            "не вистачає монет: будівництво коштує {}, у вас {}",
            cost_coins, player.coins
        )));
    }
    if cost_parts > player.parts {
        return Err(ApiError::BadRequest(format!(
            "не вистачає деталей: потрібно {}, у вас {}",
            cost_parts, player.parts
        )));
    }

    let inserted = sqlx::query(
        "INSERT INTO player_machines (player_id, machine_id) VALUES ($1, $2)
         ON CONFLICT DO NOTHING",
    )
    .bind(auth.player_id)
    .bind(&machine.id)
    .execute(&mut *tx)
    .await?;
    if inserted.rows_affected() == 0 {
        return Err(ApiError::BadRequest(format!("'{}' вже збудовано", machine.name_uk)));
    }

    sqlx::query(
        "UPDATE players SET coins = coins - $1, parts = parts - $2, updated_at = now()
         WHERE id = $3",
    )
    .bind(cost_coins)
    .bind(cost_parts)
    .bind(auth.player_id)
    .execute(&mut *tx)
    .await?;

    tx.commit().await?;

    let player = fetch_player(&state.pool, auth.player_id).await?;
    tracing::info!(player_id = %auth.player_id, machine = %machine.id, "збудовано машину");

    Ok(Json(json!({
        "player": player,
        "machine_id": machine.id,
        "level": 1,
    })))
}

pub async fn upgrade_machine(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<MachineRequest>,
) -> Result<Json<Value>, ApiError> {
    let machine = state
        .config
        .machine(&req.machine_id)
        .ok_or_else(|| ApiError::BadRequest(format!("невідома машина '{}'", req.machine_id)))?;

    let mut tx = state.pool.begin().await?;
    let player = lock_player(&mut tx, auth.player_id).await?;

    let current_level: Option<i32> = sqlx::query_scalar(
        "SELECT level FROM player_machines WHERE player_id = $1 AND machine_id = $2",
    )
    .bind(auth.player_id)
    .bind(&machine.id)
    .fetch_optional(&mut *tx)
    .await?;
    let current_level = current_level.ok_or_else(|| {
        ApiError::BadRequest(format!("спочатку збудуйте '{}'", machine.name_uk))
    })?;

    let next_level = current_level + 1;
    let level_config = machine
        .levels
        .iter()
        .find(|l| l.level as i32 == next_level)
        .ok_or_else(|| {
            ApiError::BadRequest(format!(
                "'{}' вже на максимальному рівні {}",
                machine.name_uk, current_level
            ))
        })?;

    let cost_leaves = level_config.upgrade_cost_leaves as i64;
    if cost_leaves > player.leaves {
        return Err(ApiError::BadRequest(format!(
            "не вистачає листя: покращення коштує {}, у вас {}",
            cost_leaves, player.leaves
        )));
    }

    sqlx::query(
        "UPDATE player_machines SET level = $1 WHERE player_id = $2 AND machine_id = $3",
    )
    .bind(next_level)
    .bind(auth.player_id)
    .bind(&machine.id)
    .execute(&mut *tx)
    .await?;

    sqlx::query("UPDATE players SET leaves = leaves - $1, updated_at = now() WHERE id = $2")
        .bind(cost_leaves)
        .bind(auth.player_id)
        .execute(&mut *tx)
        .await?;

    tx.commit().await?;

    let player = fetch_player(&state.pool, auth.player_id).await?;
    tracing::info!(player_id = %auth.player_id, machine = %machine.id, level = next_level, "покращено машину");

    Ok(Json(json!({
        "player": player,
        "machine_id": machine.id,
        "level": next_level,
        "craft_time_multiplier": level_config.craft_time_multiplier,
        "premium_chance": level_config.premium_chance,
    })))
}
