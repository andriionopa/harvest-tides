use std::sync::Arc;

use axum::{extract::State, routing::get, routing::patch, routing::post, Json, Router};
use farm_server::config::GameConfig;
use farm_server::state::AppState;
use farm_server::{auth, craft, fairs, farm, machines, player, puzzles, regions, trends};
use sqlx::postgres::PgPoolOptions;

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

    let app_state = AppState { config, pool };

    let app = Router::new()
        .route("/health", get(|| async { "ok" }))
        .route("/v1/config", get(get_config))
        .route("/v1/auth/guest", post(auth::guest_login))
        .route("/v1/player/me", get(player::get_me))
        .route("/v1/player/brand", patch(player::set_brand))
        .route("/v1/farm", get(farm::get_farm))
        .route("/v1/farm/plots/buy", post(farm::buy_plot))
        .route("/v1/farm/plant", post(farm::plant))
        .route("/v1/farm/harvest", post(farm::harvest))
        .route("/v1/sell", post(farm::sell))
        .route("/v1/machines", get(machines::get_machines))
        .route("/v1/machines/build", post(machines::build_machine))
        .route("/v1/machines/upgrade", post(machines::upgrade_machine))
        .route("/v1/craft", get(craft::get_jobs))
        .route("/v1/craft/start", post(craft::start_craft))
        .route("/v1/craft/collect", post(craft::collect_craft))
        .route("/v1/puzzles", get(puzzles::get_progress))
        .route("/v1/puzzles/complete", post(puzzles::complete))
        .route("/v1/trends", get(trends::get_trends))
        .route("/v1/regions", get(regions::get_regions))
        .route("/v1/regions/unlock", post(regions::unlock_region))
        .route("/v1/fair", get(fairs::get_fair))
        .route("/v1/fair/contribute", post(fairs::contribute))
        .route("/v1/fair/claim", post(fairs::claim))
        .with_state(app_state);

    let addr = std::env::var("BIND_ADDR").unwrap_or_else(|_| "0.0.0.0:3000".to_string());
    let listener = tokio::net::TcpListener::bind(&addr).await?;
    tracing::info!("сервер слухає на {addr}");
    axum::serve(listener, app).await?;
    Ok(())
}

async fn get_config(State(state): State<AppState>) -> Json<serde_json::Value> {
    Json(serde_json::to_value(&*state.config).expect("конфіг завжди серіалізується"))
}
