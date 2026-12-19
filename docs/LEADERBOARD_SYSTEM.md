# Light Wars AR — Leaderboard System

- **Redis Sorted Sets**:
  - `lb:global` (persistent, reconciled from PostgreSQL `leaderboard_scores`)
  - `lb:daily:{YYYYMMDD}` (UTC boundary, `48h` TTL)
  - `lb:weekly:{YYYYWww}` (UTC ISO week, `14d` TTL)
  - `lb:applied:{match_id}:{user_id}` (`24h` deduplication key)
- **Scoring Formula**: `kills * 100 + (500 if won) + round(accuracy * 100)` (`0` if flagged).
- **Resilience**: Redis failures never fail match ingestion; leaderboard reads fall back to PostgreSQL `leaderboard_scores`, and `LeaderboardService.reconcile_global_from_postgres()` rebuilds `lb:global` from Postgres.
- **Endpoints**: `GET /v1/leaderboards/global`, `GET /v1/leaderboards/daily`, `GET /v1/leaderboards/weekly`, `GET /v1/leaderboards/me`.
