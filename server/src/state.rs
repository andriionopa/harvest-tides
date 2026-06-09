use std::sync::Arc;

use sqlx::PgPool;

use crate::config::GameConfig;

#[derive(Clone)]
pub struct AppState {
    pub config: Arc<GameConfig>,
    pub pool: PgPool,
}
