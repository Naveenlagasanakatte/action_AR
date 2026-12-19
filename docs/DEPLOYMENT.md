# Light Wars AR — Production Deployment Architecture

## 1. Hosting & UDP Requirements
- **FastAPI Control Plane**: Stateless HTTP containers behind TLS reverse proxy (ECS / Cloud Run / Kubernetes).
- **Go Match Server (`:7777/udp`)**: Must run on **UDP-capable** compute (EC2 / ECS host-networking / Kubernetes NodePort or Agones) — never HTTP-only serverless platforms.
- **PostgreSQL 16 & Redis 7**: Managed RDS + ElastiCache (with password auth, AOF persistence, and `allkeys-lru` eviction).

## 2. Environment Separation
- Local dev: `docker-compose.yml`
- Staging/Prod: [docker-compose.prod.yml](file:///d:/my%20code/mygame/infra/deploy/docker-compose.prod.yml) + [env.staging.example](file:///d:/my%20code/mygame/infra/deploy/env.staging.example) (enforces required secrets via `:?`).

## 3. Repeatable Deployment Pipeline
1. Build & Tag (`0.12.0-rc1`) -> 2. Run `pytest`, `go test -race`, `release_audit.py` -> 3. Push container images -> 4. Deploy Staging + `alembic upgrade head` -> 5. Smoke test (`/health`, `/ready`, `/metrics`, `udp_smoke.py`) -> 6. Verify Prometheus/Grafana -> 7. Obtain user approval -> 8. Deploy Production -> 9. Verify health -> 10. Rollback if needed.
