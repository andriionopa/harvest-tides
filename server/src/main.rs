use std::net::SocketAddr;
use std::sync::Arc;

use farm_server::config::GameConfig;
use farm_server::state::AppState;
use sqlx::postgres::PgPoolOptions;
use tower_governor::governor::GovernorConfigBuilder;
use tower_governor::GovernorLayer;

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

    let database_url = std::env::var("DATABASE_URL")
        .unwrap_or_else(|_| "postgres://farm:farm@localhost:5432/farm_dev".to_string());
    let pool = PgPoolOptions::new()
        .max_connections(10)
        .connect(&database_url)
        .await?;
    sqlx::migrate!("./migrations").run(&pool).await?;
    tracing::info!("БД підключена, міграції застосовані");

    // 20 запитів/с на IP зі сплеском до 50 — щедро для гри, тісно для ботів.
    let governor_config = GovernorConfigBuilder::default()
        .per_millisecond(50)
        .burst_size(50)
        .finish()
        .expect("валідна конфігурація rate limit");

    let app = farm_server::router::app(AppState::new(config, pool))
        .layer(GovernorLayer::new(governor_config));

    let addr = std::env::var("BIND_ADDR").unwrap_or_else(|_| "0.0.0.0:3000".to_string());
    let listener = tokio::net::TcpListener::bind(&addr).await?;
    tracing::info!("сервер слухає на {addr}");
    axum::serve(listener, app.into_make_service_with_connect_info::<SocketAddr>()).await?;
    Ok(())
}
