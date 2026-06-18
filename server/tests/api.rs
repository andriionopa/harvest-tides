//! Інтеграційні тести API: ганяють повний ігровий цикл через роутер.
//! Потребують запущеного PostgreSQL (docker compose up -d); якщо БД
//! недоступна — тести пропускаються з попередженням.

use std::sync::Arc;
use std::time::Duration;

use axum::body::Body;
use axum::http::{header, Request, StatusCode};
use axum::Router;
use farm_server::config::GameConfig;
use farm_server::state::AppState;
use serde_json::{json, Value};
use sqlx::postgres::PgPoolOptions;
use tower::ServiceExt;
use uuid::Uuid;

async fn test_state() -> Option<AppState> {
    let config_dir = concat!(env!("CARGO_MANIFEST_DIR"), "/../shared/config");
    let config = GameConfig::load(config_dir).expect("конфіг має бути валідним");

    let admin = PgPoolOptions::new()
        .max_connections(1)
        .acquire_timeout(Duration::from_secs(2))
        .connect("postgres://farm:farm@localhost:5432/farm_dev")
        .await
        .ok()?;
    let _ = sqlx::query("CREATE DATABASE farm_test").execute(&admin).await;

    let pool = PgPoolOptions::new()
        .max_connections(5)
        .acquire_timeout(Duration::from_secs(2))
        .connect("postgres://farm:farm@localhost:5432/farm_test")
        .await
        .ok()?;
    sqlx::migrate!("./migrations").run(&pool).await.expect("міграції мають застосуватись");

    Some(AppState::new(Arc::new(config), pool))
}

async fn call(
    app: &Router,
    method: &str,
    path: &str,
    token: Option<&str>,
    body: Option<Value>,
) -> (StatusCode, Value) {
    let mut builder = Request::builder().method(method).uri(path);
    if let Some(token) = token {
        builder = builder.header(header::AUTHORIZATION, format!("Bearer {token}"));
    }
    let request = match body {
        Some(body) => builder
            .header(header::CONTENT_TYPE, "application/json")
            .body(Body::from(body.to_string()))
            .unwrap(),
        None => builder.body(Body::empty()).unwrap(),
    };
    let response = app.clone().oneshot(request).await.unwrap();
    let status = response.status();
    let bytes = axum::body::to_bytes(response.into_body(), usize::MAX).await.unwrap();
    let value = serde_json::from_slice(&bytes).unwrap_or(Value::Null);
    (status, value)
}

#[tokio::test]
async fn full_game_cycle() {
    let Some(state) = test_state().await else {
        eprintln!("ПРОПУЩЕНО: PostgreSQL недоступний (docker compose up -d)");
        return;
    };
    let config = state.config.clone();
    let pool = state.pool.clone();
    let app = farm_server::router::app(state);

    // --- Гостьовий вхід ---
    let device_id = Uuid::new_v4().to_string();
    let (status, login) =
        call(&app, "POST", "/v1/auth/guest", None, Some(json!({ "device_id": device_id }))).await;
    assert_eq!(status, StatusCode::OK);
    assert_eq!(login["is_new_player"], true);
    let token = login["token"].as_str().unwrap().to_string();
    let token = Some(token.as_str());
    let player_id: Uuid = login["player"]["id"].as_str().unwrap().parse().unwrap();
    let start_coins = config.progression.starting_state.coins as i64;
    assert_eq!(login["player"]["coins"], start_coins);

    // Повторний вхід — той самий гравець.
    let (_, relogin) =
        call(&app, "POST", "/v1/auth/guest", None, Some(json!({ "device_id": device_id }))).await;
    assert_eq!(relogin["is_new_player"], false);
    assert_eq!(relogin["player"]["id"], login["player"]["id"]);

    // --- Головоломки: server-authoritative (seed + replay) ---
    let (status, _) =
        call(&app, "POST", "/v1/puzzles/start", token, Some(json!({"level": 5}))).await;
    assert_eq!(status, StatusCode::BAD_REQUEST, "пропуск рівнів заборонено");

    let (status, started) =
        call(&app, "POST", "/v1/puzzles/start", token, Some(json!({"level": 1}))).await;
    assert_eq!(status, StatusCode::OK);
    let session_id = started["session_id"].as_str().unwrap().to_string();
    assert_eq!(started["goals"].as_array().unwrap().len(), 3);

    let (status, lost) = call(
        &app,
        "POST",
        "/v1/puzzles/complete",
        token,
        Some(json!({ "session_id": session_id, "moves": [] })),
    )
    .await;
    assert_eq!(status, StatusCode::OK);
    assert_eq!(lost["won"], false, "порожній лог ходів не виграє");
    assert_eq!(lost["coins_gained"].as_i64().unwrap(), 0);

    let (status, _) = call(
        &app,
        "POST",
        "/v1/puzzles/complete",
        token,
        Some(json!({ "session_id": session_id, "moves": [] })),
    )
    .await;
    assert_eq!(status, StatusCode::BAD_REQUEST, "сесія одноразова");

    let (status, _) = call(
        &app,
        "POST",
        "/v1/puzzles/complete",
        token,
        Some(json!({ "session_id": Uuid::new_v4(), "moves": [] })),
    )
    .await;
    assert_eq!(status, StatusCode::BAD_REQUEST, "невідома сесія відхиляється");

    // --- Ферма: посадка і таймер ---
    let (status, _) = call(
        &app,
        "POST",
        "/v1/farm/plant",
        token,
        Some(json!({"plot_index": 1, "crop_id": "grape"})),
    )
    .await;
    assert_eq!(status, StatusCode::BAD_REQUEST, "виноград закритий рівнем/регіоном");

    let (status, _) = call(
        &app,
        "POST",
        "/v1/farm/plant",
        token,
        Some(json!({"plot_index": 1, "crop_id": "tomato"})),
    )
    .await;
    assert_eq!(status, StatusCode::OK);

    let (status, _) =
        call(&app, "POST", "/v1/farm/harvest", token, Some(json!({"plot_index": 1}))).await;
    assert_eq!(status, StatusCode::BAD_REQUEST, "зібрати достроково не можна");

    // Перемотуємо час у БД — символ серверної авторитарності.
    sqlx::query("UPDATE plantings SET planted_at = planted_at - interval '1 day' WHERE player_id = $1")
        .bind(player_id)
        .execute(&pool)
        .await
        .unwrap();

    let (status, harvest) =
        call(&app, "POST", "/v1/farm/harvest", token, Some(json!({"plot_index": 1}))).await;
    assert_eq!(status, StatusCode::OK);
    let tomato_yield = config.crop("tomato").unwrap().yield_amount as i64;
    assert_eq!(harvest["gained"].as_i64().unwrap(), tomato_yield);

    // --- Продаж сировини: монети без листя ---
    let (status, sale) = call(
        &app,
        "POST",
        "/v1/sell",
        token,
        Some(json!({"item_id": "tomato", "amount": tomato_yield})),
    )
    .await;
    assert_eq!(status, StatusCode::OK);
    assert_eq!(sale["leaves_gained"], 0);

    // --- Машина + крафт ---
    sqlx::query("UPDATE players SET coins = 500, parts = 10 WHERE id = $1")
        .bind(player_id)
        .execute(&pool)
        .await
        .unwrap();

    let (status, _) = call(
        &app,
        "POST",
        "/v1/machines/build",
        token,
        Some(json!({"machine_id": "sauce_maker"})),
    )
    .await;
    assert_eq!(status, StatusCode::OK);

    let (status, _) = call(
        &app,
        "POST",
        "/v1/craft/start",
        token,
        Some(json!({"product_id": "tomato_sauce"})),
    )
    .await;
    assert_eq!(status, StatusCode::BAD_REQUEST, "томати вже продані — крафт неможливий");

    sqlx::query(
        "INSERT INTO inventory (player_id, item_id, amount) VALUES ($1, 'tomato', 3)
         ON CONFLICT (player_id, item_id) DO UPDATE SET amount = 3",
    )
    .bind(player_id)
    .execute(&pool)
    .await
    .unwrap();

    let (status, _) = call(
        &app,
        "POST",
        "/v1/craft/start",
        token,
        Some(json!({"product_id": "tomato_sauce"})),
    )
    .await;
    assert_eq!(status, StatusCode::OK);

    let (status, _) = call(
        &app,
        "POST",
        "/v1/craft/collect",
        token,
        Some(json!({"machine_id": "sauce_maker"})),
    )
    .await;
    assert_eq!(status, StatusCode::BAD_REQUEST, "крафт ще не готовий");

    sqlx::query("UPDATE craft_jobs SET ready_at = now() WHERE player_id = $1")
        .bind(player_id)
        .execute(&pool)
        .await
        .unwrap();

    let (status, collected) = call(
        &app,
        "POST",
        "/v1/craft/collect",
        token,
        Some(json!({"machine_id": "sauce_maker"})),
    )
    .await;
    assert_eq!(status, StatusCode::OK);
    let item_id = collected["item_id"].as_str().unwrap().to_string();

    // --- Продаж продукту: листя і, можливо, трендовий бонус ---
    let (status, sale) =
        call(&app, "POST", "/v1/sell", token, Some(json!({"item_id": item_id, "amount": 1}))).await;
    assert_eq!(status, StatusCode::OK);
    let product = config.product("tomato_sauce").unwrap();
    assert_eq!(sale["leaves_gained"].as_i64().unwrap(), product.reputation_leaves as i64);
    let (active_trend, _, _) = config.active_trend(chrono::Utc::now());
    if active_trend.product_id == "tomato_sauce" {
        assert_eq!(sale["trend_bonus"], true);
    } else {
        assert_eq!(sale["trend_bonus"], false);
    }

    // --- Бренд ---
    let (status, player) = call(
        &app,
        "PATCH",
        "/v1/player/brand",
        token,
        Some(json!({"brand_name": "Тестова Ферма"})),
    )
    .await;
    assert_eq!(status, StatusCode::OK);
    assert_eq!(player["brand_name"], "Тестова Ферма");

    // --- Ярмарок: сировину не приймає ---
    let (status, _) = call(
        &app,
        "POST",
        "/v1/fair/contribute",
        token,
        Some(json!({"item_id": "tomato", "amount": 1})),
    )
    .await;
    assert_eq!(status, StatusCode::BAD_REQUEST);
}

#[tokio::test]
async fn auth_is_enforced() {
    let Some(state) = test_state().await else {
        eprintln!("ПРОПУЩЕНО: PostgreSQL недоступний (docker compose up -d)");
        return;
    };
    let app = farm_server::router::app(state);

    let (status, _) = call(&app, "GET", "/v1/player/me", None, None).await;
    assert_eq!(status, StatusCode::UNAUTHORIZED);

    let (status, _) = call(&app, "GET", "/v1/player/me", Some("deadbeef"), None).await;
    assert_eq!(status, StatusCode::UNAUTHORIZED);

    let (status, _) = call(&app, "GET", "/health", None, None).await;
    assert_eq!(status, StatusCode::OK, "health відкритий без авторизації");
}
