"""Initial Phase 7 schema."""
import sqlalchemy as sa
from sqlalchemy.dialects import postgresql

from alembic import op

revision = "0001_initial_schema"
down_revision = None
branch_labels = None
depends_on = None


def upgrade() -> None:
    op.create_table(
        "users",
        sa.Column("id", postgresql.UUID(as_uuid=True), primary_key=True),
        sa.Column("display_name", sa.String(24), nullable=False),
        sa.Column("auth_provider", sa.String(32), nullable=False, server_default="guest"),
        sa.Column("xp", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("coins", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("created_at", sa.DateTime(timezone=True), nullable=False),
        sa.Column("updated_at", sa.DateTime(timezone=True), nullable=False),
        sa.Column("deleted_at", sa.DateTime(timezone=True), nullable=True),
        sa.CheckConstraint("xp >= 0", name="ck_users_users_xp_nonneg"),
        sa.CheckConstraint("coins >= 0", name="ck_users_users_coins_nonneg"),
    )

    op.create_table(
        "auth_identities",
        sa.Column("id", postgresql.UUID(as_uuid=True), primary_key=True),
        sa.Column(
            "user_id",
            postgresql.UUID(as_uuid=True),
            sa.ForeignKey("users.id", ondelete="CASCADE"),
            nullable=False,
        ),
        sa.Column("provider", sa.String(32), nullable=False),
        sa.Column("provider_subject", sa.String(256), nullable=False),
        sa.Column("email", sa.String(320), nullable=True),
        sa.Column("email_verified", sa.Boolean(), nullable=False, server_default="false"),
        sa.Column("created_at", sa.DateTime(timezone=True), nullable=False),
        sa.UniqueConstraint(
            "provider",
            "provider_subject",
            name="uq_auth_identities_provider_subject",
        ),
    )
    op.create_index("ix_auth_identities_user_id", "auth_identities", ["user_id"])

    op.create_table(
        "refresh_tokens",
        sa.Column("id", postgresql.UUID(as_uuid=True), primary_key=True),
        sa.Column(
            "user_id",
            postgresql.UUID(as_uuid=True),
            sa.ForeignKey("users.id", ondelete="CASCADE"),
            nullable=False,
        ),
        sa.Column("family_id", postgresql.UUID(as_uuid=True), nullable=False),
        sa.Column("token_hash", sa.String(64), nullable=False, unique=True),
        sa.Column("issued_at", sa.DateTime(timezone=True), nullable=False),
        sa.Column("expires_at", sa.DateTime(timezone=True), nullable=False),
        sa.Column("revoked_at", sa.DateTime(timezone=True), nullable=True),
        sa.Column("replaced_by", postgresql.UUID(as_uuid=True), nullable=True),
        sa.Column("user_agent", sa.String(128), nullable=True),
    )
    op.create_index("ix_refresh_tokens_family_id", "refresh_tokens", ["family_id"])
    op.create_index("ix_refresh_tokens_user_id", "refresh_tokens", ["user_id"])

    op.create_table(
        "weapon_catalog",
        sa.Column("weapon_id", sa.String(32), primary_key=True),
        sa.Column("display_name", sa.String(64), nullable=False),
        sa.Column("damage", sa.Integer(), nullable=False),
        sa.Column("fire_rate_ms", sa.Integer(), nullable=False),
        sa.Column("mag_size", sa.Integer(), nullable=False),
        sa.Column("reload_ms", sa.Integer(), nullable=False),
        sa.Column("unlock_level", sa.Integer(), nullable=False, server_default="1"),
        sa.CheckConstraint("damage > 0", name="ck_weapon_catalog_weapon_damage_pos"),
        sa.CheckConstraint("fire_rate_ms > 0", name="ck_weapon_catalog_weapon_fire_rate_pos"),
        sa.CheckConstraint("mag_size > 0", name="ck_weapon_catalog_weapon_mag_size_pos"),
        sa.CheckConstraint("reload_ms > 0", name="ck_weapon_catalog_weapon_reload_ms_pos"),
        sa.CheckConstraint("unlock_level >= 1", name="ck_weapon_catalog_weapon_unlock_level_pos"),
    )

    op.create_table(
        "user_loadouts",
        sa.Column("id", postgresql.UUID(as_uuid=True), primary_key=True),
        sa.Column(
            "user_id",
            postgresql.UUID(as_uuid=True),
            sa.ForeignKey("users.id", ondelete="CASCADE"),
            nullable=False,
        ),
        sa.Column("slot_index", sa.Integer(), nullable=False),
        sa.Column(
            "weapon_id",
            sa.String(32),
            sa.ForeignKey("weapon_catalog.weapon_id"),
            nullable=False,
        ),
        sa.Column("tactical_item", sa.String(32), nullable=False, server_default="emp_grenade"),
        sa.Column("skin_id", sa.String(64), nullable=False, server_default="default"),
        sa.CheckConstraint(
            "slot_index >= 1 AND slot_index <= 3",
            name="ck_user_loadouts_loadout_slot_range",
        ),
        sa.UniqueConstraint("user_id", "slot_index", name="uq_user_loadouts_user_slot"),
    )
    op.create_index("ix_user_loadouts_user_id", "user_loadouts", ["user_id"])

    op.create_table(
        "matches",
        sa.Column("id", postgresql.UUID(as_uuid=True), primary_key=True),
        sa.Column("mode", sa.String(16), nullable=False),
        sa.Column("room_code", sa.String(6), nullable=True),
        sa.Column("winner_team", sa.String(16), nullable=True),
        sa.Column("started_at", sa.DateTime(timezone=True), nullable=False),
        sa.Column("ended_at", sa.DateTime(timezone=True), nullable=True),
        sa.CheckConstraint(
            "mode IN ('solo', 'ffa', 'teams')",
            name="ck_matches_matches_mode_valid",
        ),
    )
    op.create_index("ix_matches_started_at", "matches", ["started_at"])

    op.create_table(
        "match_stats",
        sa.Column("id", postgresql.UUID(as_uuid=True), primary_key=True),
        sa.Column(
            "match_id",
            postgresql.UUID(as_uuid=True),
            sa.ForeignKey("matches.id", ondelete="CASCADE"),
            nullable=False,
        ),
        sa.Column(
            "user_id",
            postgresql.UUID(as_uuid=True),
            sa.ForeignKey("users.id", ondelete="CASCADE"),
            nullable=False,
        ),
        sa.Column("team_id", sa.String(16), nullable=False, server_default="none"),
        sa.Column("kills", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("deaths", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("shots_fired", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("shots_hit", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("xp_awarded", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("flagged", sa.Boolean(), nullable=False, server_default="false"),
        sa.CheckConstraint(
            "shots_hit <= shots_fired",
            name="ck_match_stats_match_stats_hits_le_fired",
        ),
        sa.CheckConstraint(
            "kills >= 0 AND deaths >= 0 AND shots_fired >= 0 AND shots_hit >= 0",
            name="ck_match_stats_match_stats_nonneg",
        ),
        sa.UniqueConstraint("match_id", "user_id", name="uq_match_stats_match_user"),
    )
    op.create_index("ix_match_stats_user_id", "match_stats", ["user_id"])


def downgrade() -> None:
    op.drop_table("match_stats")
    op.drop_table("matches")
    op.drop_table("user_loadouts")
    op.drop_table("weapon_catalog")
    op.drop_table("refresh_tokens")
    op.drop_table("auth_identities")
    op.drop_table("users")
