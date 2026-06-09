use axum::extract::State;
use axum::Json;
use chrono::Utc;
use serde::Deserialize;
use serde_json::{json, Value};

use crate::auth::AuthPlayer;
use crate::error::ApiError;
use crate::farm::lock_player;
use crate::player::fetch_player;
use crate::state::AppState;

pub async fn get_fair(
    auth: AuthPlayer,
    State(state): State<AppState>,
) -> Result<Json<Value>, ApiError> {
    let now = Utc::now();
    let (period, start, end) = state.config.fair_period(now);

    let my_points: Option<i64> = sqlx::query_scalar(
        "SELECT points FROM fair_contributions WHERE player_id = $1 AND fair_period = $2",
    )
    .bind(auth.player_id)
    .bind(period)
    .fetch_optional(&state.pool)
    .await?;

    let leaderboard: Vec<(Option<String>, i64)> = sqlx::query_as(
        "SELECT p.brand_name, fc.points
         FROM fair_contributions fc JOIN players p ON p.id = fc.player_id
         WHERE fc.fair_period = $1
         ORDER BY fc.points DESC LIMIT 10",
    )
    .bind(period)
    .fetch_all(&state.pool)
    .await?;

    let unclaimed: Vec<(i64, i64)> = sqlx::query_as(
        "SELECT fair_period, points FROM fair_contributions
         WHERE player_id = $1 AND fair_period < $2 AND NOT claimed",
    )
    .bind(auth.player_id)
    .bind(period)
    .fetch_all(&state.pool)
    .await?;

    Ok(Json(json!({
        "period": period,
        "started_at": start,
        "ends_at": end,
        "seconds_remaining": (end - now).num_seconds().max(0),
        "my_points": my_points.unwrap_or(0),
        "leaderboard": leaderboard
            .iter()
            .map(|(brand, points)| json!({
                "brand_name": brand.as_deref().unwrap_or("Безіменна ферма"),
                "points": points,
            }))
            .collect::<Vec<_>>(),
        "reward_tiers": state.config.fairs.reward_tiers,
        "unclaimed_periods": unclaimed
            .iter()
            .map(|(p, pts)| json!({ "period": p, "points": pts }))
            .collect::<Vec<_>>(),
    })))
}

#[derive(Debug, Deserialize)]
pub struct ContributeRequest {
    pub item_id: String,
    pub amount: i64,
}

pub async fn contribute(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<ContributeRequest>,
) -> Result<Json<Value>, ApiError> {
    if req.amount <= 0 {
        return Err(ApiError::BadRequest("кількість має бути більшою за 0".into()));
    }
    let (product_id, premium) = match req.item_id.strip_prefix("premium:") {
        Some(id) => (id, true),
        None => (req.item_id.as_str(), false),
    };
    let product = state.config.product(product_id).ok_or_else(|| {
        ApiError::BadRequest("на ярмарок приймається лише готова продукція".into())
    })?;

    let unit_points = if premium {
        (product.sell_price_coins as f64 * state.config.products.premium_price_multiplier).floor()
            as i64
    } else {
        product.sell_price_coins as i64
    };

    let mut tx = state.pool.begin().await?;
    lock_player(&mut tx, auth.player_id).await?;

    let deducted = sqlx::query(
        "UPDATE inventory SET amount = amount - $3
         WHERE player_id = $1 AND item_id = $2 AND amount >= $3",
    )
    .bind(auth.player_id)
    .bind(&req.item_id)
    .bind(req.amount)
    .execute(&mut *tx)
    .await?;
    if deducted.rows_affected() == 0 {
        return Err(ApiError::BadRequest(format!("недостатньо '{}' на складі", product.name_uk)));
    }

    let (period, _, _) = state.config.fair_period(Utc::now());
    let points_gained = unit_points * req.amount;
    let total_points: i64 = sqlx::query_scalar(
        "INSERT INTO fair_contributions (player_id, fair_period, points) VALUES ($1, $2, $3)
         ON CONFLICT (player_id, fair_period)
         DO UPDATE SET points = fair_contributions.points + EXCLUDED.points
         RETURNING points",
    )
    .bind(auth.player_id)
    .bind(period)
    .bind(points_gained)
    .fetch_one(&mut *tx)
    .await?;

    tx.commit().await?;
    tracing::info!(player_id = %auth.player_id, item = %req.item_id, points_gained, "внесок на ярмарок");

    Ok(Json(json!({
        "period": period,
        "points_gained": points_gained,
        "total_points": total_points,
        "current_tier": state.config.fair_tier_for(total_points as u64),
    })))
}

#[derive(Debug, Deserialize)]
pub struct ClaimRequest {
    pub period: i64,
}

pub async fn claim(
    auth: AuthPlayer,
    State(state): State<AppState>,
    Json(req): Json<ClaimRequest>,
) -> Result<Json<Value>, ApiError> {
    let (current_period, _, _) = state.config.fair_period(Utc::now());
    if req.period >= current_period {
        return Err(ApiError::BadRequest("цей ярмарок ще триває".into()));
    }

    let mut tx = state.pool.begin().await?;
    let player_before = lock_player(&mut tx, auth.player_id).await?;

    let points: Option<i64> = sqlx::query_scalar(
        "UPDATE fair_contributions SET claimed = TRUE
         WHERE player_id = $1 AND fair_period = $2 AND NOT claimed
         RETURNING points",
    )
    .bind(auth.player_id)
    .bind(req.period)
    .fetch_optional(&mut *tx)
    .await?;
    let points = points.ok_or_else(|| {
        ApiError::BadRequest("нагороду вже забрано або ви не брали участь".into())
    })?;

    let tier = state.config.fair_tier_for(points as u64);
    let (reward_leaves, reward_coins) = tier.map_or((0, 0), |t| (t.leaves as i64, t.coins as i64));

    let new_lifetime: i64 = sqlx::query_scalar(
        "UPDATE players
         SET coins = coins + $1, leaves = leaves + $2, lifetime_leaves = lifetime_leaves + $2,
             updated_at = now()
         WHERE id = $3
         RETURNING lifetime_leaves",
    )
    .bind(reward_coins)
    .bind(reward_leaves)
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
        player_id = %auth.player_id, period = req.period, points,
        reward_coins, reward_leaves, "забрано нагороду ярмарку"
    );

    Ok(Json(json!({
        "player": player,
        "period": req.period,
        "points": points,
        "reward_coins": reward_coins,
        "reward_leaves": reward_leaves,
        "level_up": level_up,
    })))
}
