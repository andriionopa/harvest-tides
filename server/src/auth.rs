use axum::extract::{FromRequestParts, State};
use axum::http::header::AUTHORIZATION;
use axum::http::request::Parts;
use axum::Json;
use chrono::{Duration, Utc};
use rand::RngCore;
use serde::{Deserialize, Serialize};
use sha2::{Digest, Sha256};
use uuid::Uuid;

use crate::error::ApiError;
use crate::player::{fetch_player, Player};
use crate::state::AppState;

const SESSION_DAYS: i64 = 30;

#[derive(Debug, Deserialize)]
pub struct GuestLoginRequest {
    pub device_id: String,
}

#[derive(Debug, Serialize)]
pub struct GuestLoginResponse {
    pub token: String,
    pub is_new_player: bool,
    pub player: Player,
}

fn hash_token(token: &str) -> String {
    hex::encode(Sha256::digest(token.as_bytes()))
}

fn generate_token() -> String {
    let mut bytes = [0u8; 32];
    rand::rng().fill_bytes(&mut bytes);
    hex::encode(bytes)
}

pub async fn guest_login(
    State(state): State<AppState>,
    Json(req): Json<GuestLoginRequest>,
) -> Result<Json<GuestLoginResponse>, ApiError> {
    let device_id = req.device_id.trim();
    if device_id.is_empty() || device_id.len() > 128 {
        return Err(ApiError::BadRequest("некоректний device_id".into()));
    }

    let mut tx = state.pool.begin().await?;

    let existing: Option<Uuid> = sqlx::query_scalar(
        "SELECT player_id FROM identities WHERE provider = 'device' AND provider_user_id = $1",
    )
    .bind(device_id)
    .fetch_optional(&mut *tx)
    .await?;

    let (player_id, is_new_player) = match existing {
        Some(id) => (id, false),
        None => {
            let start = &state.config.progression.starting_state;
            let player_id: Uuid = sqlx::query_scalar(
                "INSERT INTO players (coins, leaves, parts, plots_owned)
                 VALUES ($1, $2, $3, $4) RETURNING id",
            )
            .bind(start.coins as i64)
            .bind(start.leaves as i64)
            .bind(start.parts as i32)
            .bind(start.plots_owned as i32)
            .fetch_one(&mut *tx)
            .await?;

            sqlx::query(
                "INSERT INTO identities (player_id, provider, provider_user_id)
                 VALUES ($1, 'device', $2)",
            )
            .bind(player_id)
            .bind(device_id)
            .execute(&mut *tx)
            .await?;

            (player_id, true)
        }
    };

    let token = generate_token();
    sqlx::query("INSERT INTO sessions (token_hash, player_id, expires_at) VALUES ($1, $2, $3)")
        .bind(hash_token(&token))
        .bind(player_id)
        .bind(Utc::now() + Duration::days(SESSION_DAYS))
        .execute(&mut *tx)
        .await?;

    tx.commit().await?;

    let player = fetch_player(&state.pool, player_id).await?;
    tracing::info!(%player_id, is_new_player, "гостьовий вхід");

    Ok(Json(GuestLoginResponse { token, is_new_player, player }))
}

pub struct AuthPlayer {
    pub player_id: Uuid,
}

impl FromRequestParts<AppState> for AuthPlayer {
    type Rejection = ApiError;

    async fn from_request_parts(
        parts: &mut Parts,
        state: &AppState,
    ) -> Result<Self, Self::Rejection> {
        let token = parts
            .headers
            .get(AUTHORIZATION)
            .and_then(|v| v.to_str().ok())
            .and_then(|v| v.strip_prefix("Bearer "))
            .ok_or(ApiError::Unauthorized("потрібен заголовок Authorization: Bearer <token>"))?;

        let player_id: Option<Uuid> = sqlx::query_scalar(
            "SELECT player_id FROM sessions WHERE token_hash = $1 AND expires_at > now()",
        )
        .bind(hash_token(token))
        .fetch_optional(&state.pool)
        .await?;

        match player_id {
            Some(player_id) => Ok(AuthPlayer { player_id }),
            None => Err(ApiError::Unauthorized("сесія недійсна або прострочена")),
        }
    }
}
