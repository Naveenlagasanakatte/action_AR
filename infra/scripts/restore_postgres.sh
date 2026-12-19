#!/usr/bin/env bash
set -euo pipefail
DUMP_FILE="${1:?Usage: restore_postgres.sh <path_to_dump>}"
pg_restore -h "${POSTGRES_HOST:-localhost}" -U "${POSTGRES_USER:-lightwars}" -d "${POSTGRES_DB:-lightwars}" --clean --if-exists "$DUMP_FILE"
echo "Restore complete from $DUMP_FILE. Run LeaderboardService.reconcile_global_from_postgres() if Redis was flushed."
