use axum::extract::State;
use axum::routing::{get, patch, post};
use axum::{Json, Router};

use crate::state::AppState;
use crate::{auth, craft, fairs, farm, machines, ninja, player, puzzles, recipe, regions, trends};

pub fn app(state: AppState) -> Router {
    Router::new()
        .route("/health", get(|| async { "ok" }))
        .route("/v1/config", get(get_config))
        .route("/v1/config/version", get(get_config_version))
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
        .route("/v1/puzzles/start", post(puzzles::start))
        .route("/v1/puzzles/complete", post(puzzles::complete))
        .route("/v1/ninja/start", post(ninja::start))
        .route("/v1/ninja/complete", post(ninja::complete))
        .route("/v1/recipe/start", post(recipe::start))
        .route("/v1/recipe/complete", post(recipe::complete))
        .route("/v1/trends", get(trends::get_trends))
        .route("/v1/regions", get(regions::get_regions))
        .route("/v1/regions/unlock", post(regions::unlock_region))
        .route("/v1/fair", get(fairs::get_fair))
        .route("/v1/fair/contribute", post(fairs::contribute))
        .route("/v1/fair/claim", post(fairs::claim))
        .with_state(state)
}

async fn get_config(State(state): State<AppState>) -> Json<serde_json::Value> {
    Json(serde_json::json!({
        "version": state.config_version,
        "config": serde_json::to_value(&*state.config).expect("конфіг завжди серіалізується"),
    }))
}

async fn get_config_version(State(state): State<AppState>) -> Json<serde_json::Value> {
    Json(serde_json::json!({ "version": state.config_version }))
}
