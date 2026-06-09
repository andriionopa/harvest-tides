use std::sync::Arc;

use sha2::{Digest, Sha256};
use sqlx::PgPool;

use crate::config::GameConfig;

#[derive(Clone)]
pub struct AppState {
    pub config: Arc<GameConfig>,
    pub config_version: String,
    pub pool: PgPool,
}

impl AppState {
    pub fn new(config: Arc<GameConfig>, pool: PgPool) -> Self {
        let serialized = serde_json::to_vec(&*config).expect("конфіг завжди серіалізується");
        let config_version = hex::encode(&Sha256::digest(&serialized)[..8]);
        Self { config, config_version, pool }
    }
}
