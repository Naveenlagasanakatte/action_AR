# Light Wars AR — API Security & OWASP API Top 10 (2023)

## 1. Threat Controls
- **API1 (BOLA)**: Every `/v1/me/*` and `/v1/rooms/*` query binds to `get_current_user` (`claims["sub"]`); non-members receive only limited room previews (no `user_id`s).
- **API2 (Broken Auth)**: Guest accounts use 256-bit opaque refresh tokens stored as SHA-256 hashes; no `device_id` takeover; rotation + 10 s grace + reuse family revocation; production startup refuses weak `<32 B` secrets.
- **API3 (Broken Object Property Level Auth)**: Pydantic `extra="forbid"` on every request model; XP/unlocks/coins are strictly server-derived.
- **API4 (Unrestricted Resource Consumption)**: Redis Lua sliding-window rate limits (`Retry-After`, `RateLimit-*`), 16 KB body cap (`413`), request timeout, room TTLs + 4 h cap, fail-closed on `/v1/auth/guest` when Redis is down, fail-open on general routes.
- **API6 (Sensitive Business Flows)**: Anti-enumeration 404 limiter on rooms; Solo XP plausibility checks & daily cap.
- **API8 (Security Misconfiguration)**: CORS off by default; Swagger/ReDoc disabled when `APP_ENV=production`; `X-Forwarded-For` trusted only from `TRUSTED_PROXIES`; `/internal/*` protected by HMAC-SHA256 (`60 s` skew) + optional `INTERNAL_ALLOWED_IPS` and must be blocked at public ingress.
- **Privacy & Retention**: No camera frames or IPs stored in DB; `DELETE /v1/me` revokes tokens, deletes identities/loadouts, and anonymizes `users.display_name = "Deleted player"` while retaining anonymized `match_stats`.
