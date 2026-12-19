"""Idempotent weapon catalog seed from /infra/seed/weapon_catalog.json."""
import json
import pathlib

import sqlalchemy as sa
from alembic import op

revision = "0002_seed_weapons"
down_revision = "0001_initial_schema"
branch_labels = None
depends_on = None


def _find_catalog_path() -> pathlib.Path:
    for candidate in (
        pathlib.Path("/app/infra/seed/weapon_catalog.json"),
        pathlib.Path(__file__).resolve().parents[3] / "infra" / "seed" / "weapon_catalog.json",
    ):
        if candidate.exists():
            return candidate
    raise FileNotFoundError("infra/seed/weapon_catalog.json not found")


def upgrade() -> None:
    data = json.loads(_find_catalog_path().read_text(encoding="utf-8"))
    conn = op.get_bind()
    stmt = sa.text(
        """
        INSERT INTO weapon_catalog (
            weapon_id,
            display_name,
            damage,
            fire_rate_ms,
            mag_size,
            reload_ms,
            unlock_level,
        )
        VALUES (:weaponId, :displayName, :damage, :fireRateMs, :magSize, :reloadMs, :unlockLevel)
        ON CONFLICT (weapon_id) DO UPDATE SET
            display_name = EXCLUDED.display_name,
            damage = EXCLUDED.damage,
            fire_rate_ms = EXCLUDED.fire_rate_ms,
            mag_size = EXCLUDED.mag_size,
            reload_ms = EXCLUDED.reload_ms,
            unlock_level = EXCLUDED.unlock_level
        """
    )
    for w in data["weapons"]:
        conn.execute(stmt, w)


def downgrade() -> None:
    op.execute("DELETE FROM weapon_catalog WHERE weapon_id IN ('pistol', 'smg', 'rocket')")
