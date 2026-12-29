"""Phase 10 progression, economy, leaderboards, and IAP tables."""
import sqlalchemy as sa
from sqlalchemy.dialects import postgresql

from alembic import op

revision = "0003_progression_economy_iap"
down_revision = "0002_seed_weapons"
branch_labels = None
depends_on = None


def upgrade() -> None:
    op.add_column(
        "users",
        sa.Column("active_loadout_slot", sa.Integer(), nullable=False, server_default="1"),
    )
    op.add_column(
        "matches",
        sa.Column("mvp_user_id", postgresql.UUID(as_uuid=True), nullable=True),
    )
    op.add_column(
        "matches",
        sa.Column("duration_s", sa.Integer(), nullable=False, server_default="0"),
    )
    op.create_foreign_key(
        "fk_matches_mvp_user",
        "matches",
        "users",
        ["mvp_user_id"],
        ["id"],
        ondelete="SET NULL",
    )

    op.add_column(
        "weapon_catalog",
        sa.Column("category", sa.String(32), nullable=False, server_default="sidearm"),
    )
    op.add_column(
        "weapon_catalog",
        sa.Column("description", sa.String(256), nullable=False, server_default=""),
    )
    op.add_column(
        "weapon_catalog",
        sa.Column("unlock_type", sa.String(32), nullable=False, server_default="level"),
    )
    op.add_column(
        "weapon_catalog",
        sa.Column("unlock_cost_coins", sa.Integer(), nullable=False, server_default="0"),
    )
    op.add_column(
        "weapon_catalog",
        sa.Column("rarity", sa.String(24), nullable=False, server_default="common"),
    )
    op.add_column(
        "weapon_catalog",
        sa.Column(
            "is_available",
            sa.Boolean(),
            nullable=False,
            server_default=sa.text("true"),
        ),
    )

    op.create_table(
        "player_inventory",
        sa.Column("id", postgresql.UUID(as_uuid=True), primary_key=True),
        sa.Column(
            "user_id",
            postgresql.UUID(as_uuid=True),
            sa.ForeignKey("users.id", ondelete="CASCADE"),
            nullable=False,
        ),
        sa.Column("item_type", sa.String(16), nullable=False),
        sa.Column("item_id", sa.String(64), nullable=False),
        sa.Column("source", sa.String(32), nullable=False, server_default="progression"),
        sa.Column(
            "acquired_at",
            sa.DateTime(timezone=True),
            nullable=False,
            server_default=sa.func.now(),
        ),
        sa.CheckConstraint(
            "item_type IN ('weapon', 'tactical', 'skin')",
            name="inv_item_type_valid",
        ),
        sa.UniqueConstraint(
            "user_id",
            "item_type",
            "item_id",
            name="uq_player_inventory_user_item",
        ),
    )
    op.create_index("ix_player_inventory_user_id", "player_inventory", ["user_id"])

    op.create_table(
        "player_rewards",
        sa.Column("id", postgresql.UUID(as_uuid=True), primary_key=True),
        sa.Column(
            "user_id",
            postgresql.UUID(as_uuid=True),
            sa.ForeignKey("users.id", ondelete="CASCADE"),
            nullable=False,
        ),
        sa.Column("source_type", sa.String(32), nullable=False),
        sa.Column("source_id", sa.String(64), nullable=False),
        sa.Column("reward_type", sa.String(32), nullable=False),
        sa.Column("reward_payload_json", sa.Text(), nullable=False, server_default="{}"),
        sa.Column("status", sa.String(16), nullable=False, server_default="pending"),
        sa.Column(
            "created_at",
            sa.DateTime(timezone=True),
            nullable=False,
            server_default=sa.func.now(),
        ),
        sa.Column("claimed_at", sa.DateTime(timezone=True), nullable=True),
        sa.CheckConstraint("status IN ('pending', 'claimed')", name="reward_status_valid"),
        sa.UniqueConstraint(
            "user_id",
            "source_type",
            "source_id",
            name="uq_player_rewards_idempotent",
        ),
    )
    op.create_index("ix_player_rewards_user_status", "player_rewards", ["user_id", "status"])

    op.create_table(
        "purchase_transactions",
        sa.Column("id", postgresql.UUID(as_uuid=True), primary_key=True),
        sa.Column(
            "user_id",
            postgresql.UUID(as_uuid=True),
            sa.ForeignKey("users.id", ondelete="CASCADE"),
            nullable=False,
        ),
        sa.Column("platform", sa.String(16), nullable=False),
        sa.Column("product_id", sa.String(128), nullable=False),
        sa.Column("store_transaction_id", sa.String(128), nullable=False),
        sa.Column("purchase_token_hash", sa.String(64), nullable=False),
        sa.Column("status", sa.String(24), nullable=False, server_default="created"),
        sa.Column("raw_status_reason", sa.String(256), nullable=True),
        sa.Column(
            "created_at",
            sa.DateTime(timezone=True),
            nullable=False,
            server_default=sa.func.now(),
        ),
        sa.Column("verified_at", sa.DateTime(timezone=True), nullable=True),
        sa.Column(
            "updated_at",
            sa.DateTime(timezone=True),
            nullable=False,
            server_default=sa.func.now(),
        ),
        sa.CheckConstraint(
            "platform IN ('apple', 'google', 'sandbox')",
            name="iap_platform_valid",
        ),
        sa.CheckConstraint(
            "status IN ('created','pending','verification','granted',"
            "'cancelled','failed','rejected','refunded','revoked')",
            name="iap_status_valid",
        ),
        sa.UniqueConstraint(
            "platform",
            "store_transaction_id",
            name="uq_purchase_platform_tx",
        ),
    )
    op.create_index("ix_purchase_transactions_user_id", "purchase_transactions", ["user_id"])

    op.create_table(
        "player_entitlements",
        sa.Column("id", postgresql.UUID(as_uuid=True), primary_key=True),
        sa.Column(
            "user_id",
            postgresql.UUID(as_uuid=True),
            sa.ForeignKey("users.id", ondelete="CASCADE"),
            nullable=False,
        ),
        sa.Column("product_id", sa.String(128), nullable=False),
        sa.Column(
            "transaction_id",
            postgresql.UUID(as_uuid=True),
            sa.ForeignKey("purchase_transactions.id", ondelete="SET NULL"),
            nullable=True,
        ),
        sa.Column("active", sa.Boolean(), nullable=False, server_default=sa.text("true")),
        sa.Column(
            "granted_at",
            sa.DateTime(timezone=True),
            nullable=False,
            server_default=sa.func.now(),
        ),
        sa.Column("revoked_at", sa.DateTime(timezone=True), nullable=True),
        sa.UniqueConstraint(
            "user_id",
            "product_id",
            name="uq_player_entitlement_user_product",
        ),
    )
    op.create_index("ix_player_entitlements_user_id", "player_entitlements", ["user_id"])

    op.create_table(
        "leaderboard_scores",
        sa.Column(
            "user_id",
            postgresql.UUID(as_uuid=True),
            sa.ForeignKey("users.id", ondelete="CASCADE"),
            primary_key=True,
        ),
        sa.Column("global_score", sa.BigInteger(), nullable=False, server_default="0"),
        sa.Column("matches_played", sa.Integer(), nullable=False, server_default="0"),
        sa.Column(
            "updated_at",
            sa.DateTime(timezone=True),
            nullable=False,
            server_default=sa.func.now(),
        ),
    )


def downgrade() -> None:
    op.drop_table("leaderboard_scores")
    op.drop_index("ix_player_entitlements_user_id", table_name="player_entitlements")
    op.drop_table("player_entitlements")
    op.drop_index("ix_purchase_transactions_user_id", table_name="purchase_transactions")
    op.drop_table("purchase_transactions")
    op.drop_index("ix_player_rewards_user_status", table_name="player_rewards")
    op.drop_table("player_rewards")
    op.drop_index("ix_player_inventory_user_id", table_name="player_inventory")
    op.drop_table("player_inventory")

    op.drop_column("weapon_catalog", "is_available")
    op.drop_column("weapon_catalog", "rarity")
    op.drop_column("weapon_catalog", "unlock_cost_coins")
    op.drop_column("weapon_catalog", "unlock_type")
    op.drop_column("weapon_catalog", "description")
    op.drop_column("weapon_catalog", "category")

    op.drop_constraint("fk_matches_mvp_user", "matches", type_="foreignkey")
    op.drop_column("matches", "duration_s")
    op.drop_column("matches", "mvp_user_id")
    op.drop_column("users", "active_loadout_slot")
