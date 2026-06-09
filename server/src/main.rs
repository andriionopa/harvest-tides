mod config;

use std::sync::Arc;

use axum::{extract::State, routing::get, Json, Router};
use config::GameConfig;

#[tokio::main]
async fn main() -> anyhow::Result<()> {
    tracing_subscriber::fmt().init();

    let config_dir =
        std::env::var("CONFIG_DIR").unwrap_or_else(|_| "../shared/config".to_string());
    let config = Arc::new(GameConfig::load(&config_dir)?);
    tracing::info!(
        crops = config.crops.crops.len(),
        products = config.products.products.len(),
        machines = config.machines.machines.len(),
        "конфіг завантажено і провалідовано"
    );

    let app = Router::new()
        .route("/health", get(|| async { "ok" }))
        .route("/v1/config", get(get_config))
        .with_state(config);

    let addr = std::env::var("BIND_ADDR").unwrap_or_else(|_| "0.0.0.0:3000".to_string());
    let listener = tokio::net::TcpListener::bind(&addr).await?;
    tracing::info!("сервер слухає на {addr}");
    axum::serve(listener, app).await?;
    Ok(())
}

async fn get_config(State(config): State<Arc<GameConfig>>) -> Json<serde_json::Value> {
    Json(serde_json::to_value(&*config).expect("конфіг завжди серіалізується"))
}
