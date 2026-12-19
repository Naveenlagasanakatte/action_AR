# Light Wars AR — Player Progression System

- **Centralized Curve**: `backend-api/app/domain/progression.py` defines `xp_for_level(L) = 50 * L * (L - 1)` (`MAX_LEVEL = 50`).
- **Profile & Progression API**: `GET /v1/me/profile`, `GET /v1/me/progression`, `GET /v1/me/rewards`, `POST /v1/me/rewards/claim`.
- **Idempotency**: `player_rewards` enforces `UNIQUE(user_id, source_type, source_id)` so match results and level-up rewards can never be double-granted.
- **MVP Selection (`domain/mvp.py`)**: Deterministic score `kills*100 + assists*40 + round(acc*50) + (50 if win) - deaths*15`, tie-broken by fewer deaths, higher accuracy, then lexicographical `user_id`. Flagged players are excluded.
