# Phase 07 — Backend API

> **Scope**: Authoritative FastAPI control plane (`/v1` auth, guest/link/login/delete, Redis Lua rooms, QR + EdDSA match tickets + JWKS, SQLAlchemy 2.0 async + Alembic migrations seeded from `/infra/seed/weapon_catalog.json`, progression/loadouts/stats, HMAC-signed `/internal/matches/{id}/result`, RFC 7807 errors, rate limiting, and OpenAPI export).
> **Initial Targets**: All TTLs (`ROOM_TTL_SECONDS=1800`, `4h` max), rate limits, XP caps (`solo_daily_xp_cap=1500`, `pvp_match_xp_cap=500`), and `loadcheck.py` p95 (`< 150 ms`) are initial configurable targets.

## 1. Key Decisions
- **Docker Build Context**: `docker-compose.yml` builds `backend-api` from repo root (`.`) with `dockerfile: backend-api/Dockerfile` so `/infra/seed/weapon_catalog.json` is copied directly as the single source of truth.
- **Additive Schema Changes**: `users.updated_at`, `users.deleted_at`, `match_stats.flagged`, `auth_identities`, `refresh_tokens`, plus `CHECK` constraints and explicit `MetaData` constraint naming.
- **Redis Layout**: `room:{code}` (hash), `room:{code}:players` (hash `user_id -> JSON`), `user_room:{user_id} -> code` (with stale self-healing).

## 2. Observed Verification Output (This Environment)
### `pytest` (`backend-api`)
```text
tests/test_auth_and_api.py::test_production_refuses_weak_jwt_secret PASSED [  8%]
tests/test_auth_and_api.py::test_auth_lifecycle_grace_reuse_and_rfc7807_validation PASSED [ 16%]
tests/test_auth_and_api.py::test_config_jwks_and_hmac_verification PASSED [ 25%]
tests/test_domain_pure.py::test_room_codes_alphabet_normalization_and_100k_uniformity PASSED [ 33%]
tests/test_domain_pure.py::test_progression_boundaries_cap_and_unlocks PASSED [ 41%]
tests/test_domain_pure.py::test_scoring_pvp_and_solo_plausibility PASSED [ 50%]
tests/test_domain_pure.py::test_display_name_validation_rejects_unicode_tricks PASSED [ 58%]
tests/test_domain_pure.py::test_access_jwt_and_match_ticket_security PASSED [ 66%]
tests/test_health.py::test_health_returns_ok_with_version_and_uptime PASSED [ 75%]
tests/test_health.py::test_ready_returns_200_when_postgres_and_redis_healthy PASSED [ 83%]
tests/test_health.py::test_ready_returns_503_when_dependency_fails PASSED [ 91%]
tests/test_integration_postgres_redis.py::test_postgres_redis_integration_placeholder SKIPPED [100%]
================== 11 passed, 1 skipped, 1 warning in 2.28s ===================
```

### OpenAPI & Match Ticket Test Vector
```text
python backend-api/scripts/export_openapi.py -> Exported OpenAPI spec to D:\my code\mygame\docs\openapi.json
python infra/tools/gen_keys.py --vector docs/test-vectors/match_ticket.json -> Exit 0
```

### Commands Requiring Docker / Full Dev Toolchain
`docker`, `ruff`, `mypy`, `pip-audit`, `asyncpg`, `redis`, and `segno` are not installed in this local CLI environment. Run in CI or a Docker host:
```bash
docker compose up -d --build --wait
python infra/scripts/e2e_smoke.py
python infra/scripts/loadcheck.py
cd backend-api && ruff check . && mypy app && pip-audit -r requirements.txt
cd backend-api && alembic upgrade head && alembic downgrade base && alembic upgrade head && alembic check
```

## 3. Manual Checklist
- [ ] Open `/docs` (Swagger) in a browser; test **Authorize** with a guest `access_token`.
- [ ] From a phone on cellular over HTTPS, call `GET /v1/config` and `GET /health`; record latency.
- [ ] Two phones on the same Wi-Fi/carrier create guests and rooms without hitting CGNAT rate limits.
- [ ] Set phone clock 10 minutes wrong; verify login and refresh still work via `expires_in`.
- [ ] Scan `GET /v1/rooms/{code}/qr?format=svg` with phone camera; confirm `lightwars://join?c=XXXXXX`.
- [ ] Verify `MATCH_SERVER_PUBLIC_ADDRS` is reachable from a phone (not a Docker-internal hostname).
- [ ] Perform a `pg_dump` backup & restore drill and verify `alembic upgrade head` on the restored DB.
- [ ] Prepare Apple Developer (Sign in with Apple Service/App ID) & Play Console (Play Games Services OAuth client) credentials before replacing the `AppleIdentityVerifier` / `GooglePlayGamesIdentityVerifier` stubs.
- [ ] Review `/docs/SECURITY_API.md` against OWASP API Top 10 (2023).
