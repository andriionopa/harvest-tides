# Harvest Tides

Harvest Tides is an in-development 2.5D mobile farm game built with Unity and a Rust backend. The current prototype combines an island farm map, resource progression, crafting, storage, seasonal fair systems, and lightweight mini-games.

The project is not finished yet. It is published as a work-in-progress snapshot to show the architecture, gameplay direction, and active development state.

## Current Gameplay Direction

- 2.5D island farm map with zoom, pan, crop markers, animated water, and a sailboat detail.
- Farm progression with coins, leaves, parts, fields, crops, and timed growth.
- Storage and inventory screens connected to backend state.
- Machines, crafting jobs, upgrades, and product recipes.
- Regional unlocks and product trends.
- Fair contribution and reward systems.
- Mini-games for match-3, fruit slicing, and recipe assembly.
- Guest-session flow for fast testing on device or in the Unity editor.

## Tech Stack

- Unity client with C# gameplay, UI, map, and mini-game logic.
- Rust backend using Axum, Tokio, SQLx, and PostgreSQL.
- Shared JSON configuration for crops, products, machines, regions, fairs, puzzles, recipes, trends, and progression.
- Docker Compose for local PostgreSQL.

## Repository Layout

```text
client/          Unity project
server/          Rust game backend
shared/config/   Game balance and content configuration
tools/           Asset and sprite processing helpers
docker-compose.yml
```

## Local Backend Setup

Start PostgreSQL:

```bash
docker compose up -d
```

Run the server:

```bash
cd server
cargo run
```

By default the backend uses:

```text
postgres://farm:farm@localhost:5432/farm_dev
```

Override it with `DATABASE_URL` when needed.

The Docker Compose credentials are development defaults only. Override `POSTGRES_USER`, `POSTGRES_PASSWORD`, and `POSTGRES_DB` for any shared environment.

## Unity Setup

1. Open `client/` in Unity.
2. Use the Unity version from `client/ProjectSettings/ProjectVersion.txt`.
3. Start the backend on `http://localhost:3000`.
4. Open one of the included scenes, such as `map`, `Farm`, `Field`, `Storage`, `Fair`, `Saucery`, or `MiniGame`.
5. Enter Play Mode.

The client currently targets the local backend during development.

## Backend API Areas

- Guest authentication
- Player profile and brand name
- Farm state, planting, harvesting, selling
- Fields and region unlocks
- Machines and crafting jobs
- Match-3 puzzle sessions
- Fruit slicing sessions
- Recipe mini-game sessions
- Trends and fair events
- Shared config versioning

## Development Status

Implemented prototype pieces:

- Core backend data model and migrations
- Unity map and farm screens
- Storage, fair, field, saucery, and mini-game scenes
- JSON-driven game economy and progression
- Early 2.5D visual pass with farm assets and water animation

Still in progress:

- Final mobile UX polish
- Production build pipeline
- Authentication beyond guest sessions
- Cloud deployment
- Balancing and content expansion
- Save-state edge cases and offline behavior

## Notes

This is a development snapshot, not a finished release. Secrets, local builds, generated Unity folders, and environment files are intentionally excluded from git.
