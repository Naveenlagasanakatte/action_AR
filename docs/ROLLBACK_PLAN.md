# Light Wars AR — Rollback Plan

- **Mobile App**: Installed APK/IPA versions cannot be downgraded on user devices; halt staged Play/App Store rollout immediately and ship a hotfix bump (`buildNumber + 1`).
- **FastAPI Backend**: Roll back container image tag (`0.12.0-rc1` -> previous); keep Alembic migrations backward-compatible (`0003` is purely additive).
- **PostgreSQL**: Avoid destructive down-migrations in production; restore from `pg_dump` / PITR (`restore_postgres.sh`) only for catastrophic corruption.
- **Go Match Server**: Drain active rooms (`SIGTERM` graceful shutdown), roll back container tag.
- **Redis**: Flush corrupted leaderboard keys and run `LeaderboardService.reconcile_global_from_postgres()`.
