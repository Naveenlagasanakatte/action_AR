#!/usr/bin/env bash
set -euo pipefail
STAMP=$(date -u +"%Y%m%dT%H%M%SZ")
OUT_DIR="${BACKUP_DIR:-./backups}"
mkdir -p "$OUT_DIR"
pg_dump -h "${POSTGRES_HOST:-localhost}" -U "${POSTGRES_USER:-lightwars}" -d "${POSTGRES_DB:-lightwars}" -Fc -f "${OUT_DIR}/lightwars_${STAMP}.dump"
echo "Backup created: ${OUT_DIR}/lightwars_${STAMP}.dump"
