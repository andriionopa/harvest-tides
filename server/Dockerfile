FROM rust:1.94-slim AS builder
WORKDIR /app
COPY server/Cargo.toml server/Cargo.lock server/
COPY server/src server/src
COPY server/migrations server/migrations
COPY shared/config shared/config
WORKDIR /app/server
RUN cargo build --release --bin farm-server

FROM debian:bookworm-slim
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates \
    && rm -rf /var/lib/apt/lists/*
COPY --from=builder /app/server/target/release/farm-server /usr/local/bin/farm-server
COPY shared/config /app/shared/config
ENV CONFIG_DIR=/app/shared/config
EXPOSE 3000
CMD ["farm-server"]
