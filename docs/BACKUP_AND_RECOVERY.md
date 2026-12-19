# Light Wars AR — Backup & Disaster Recovery

## 1. Targets (Proposed — Not Yet Live-Tested)
- **PostgreSQL RPO**: `<= 5 minutes` (automated daily snapshots + WAL archiving / PITR).
- **PostgreSQL RTO**: `<= 30 minutes`.
- **Redis**: Ephemeral cache/rooms + daily/weekly ZSETs. Global leaderboard (`lb:global`) is durably backed by PostgreSQL `leaderboard_scores` and rebuilt via `LeaderboardService.reconcile_global_from_postgres()`.

## 2. Scripts
- Backup: [backup_postgres.sh](file:///d:/my%20code/mygame/infra/scripts/backup_postgres.sh) (`pg_dump -Fc`)
- Restore: [restore_postgres.sh](file:///d:/my%20code/mygame/infra/scripts/restore_postgres.sh) (`pg_restore --clean --if-exists`)
