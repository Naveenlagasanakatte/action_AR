import uuid
from datetime import UTC, datetime

from sqlalchemy import (
    BigInteger,
    Boolean,
    CheckConstraint,
    Column,
    DateTime,
    ForeignKey,
    Index,
    Integer,
    String,
    Text,
    UniqueConstraint,
)
from sqlalchemy.dialects.postgresql import UUID

from app.db.base import Base


def utcnow() -> datetime:
    return datetime.now(UTC)


class User(Base):
    __tablename__ = "users"
    __table_args__ = (
        CheckConstraint("xp >= 0", name="users_xp_nonneg"),
        CheckConstraint("coins >= 0", name="users_coins_nonneg"),
    )

    id = Column(UUID(as_uuid=True), primary_key=True, default=uuid.uuid4)
    display_name = Column(String(24), nullable=False)
    auth_provider = Column(String(32), nullable=False, default="guest")
    xp = Column(Integer, nullable=False, default=0)
    coins = Column(Integer, nullable=False, default=0)
    active_loadout_slot = Column(Integer, nullable=False, default=1)
    created_at = Column(DateTime(timezone=True), nullable=False, default=utcnow)
    updated_at = Column(DateTime(timezone=True), nullable=False, default=utcnow, onupdate=utcnow)
    deleted_at = Column(DateTime(timezone=True), nullable=True)


class AuthIdentity(Base):
    __tablename__ = "auth_identities"
    __table_args__ = (
        UniqueConstraint(
            "provider",
            "provider_subject",
            name="uq_auth_identities_provider_subject",
        ),
    )

    id = Column(UUID(as_uuid=True), primary_key=True, default=uuid.uuid4)
    user_id = Column(
        UUID(as_uuid=True),
        ForeignKey("users.id", ondelete="CASCADE"),
        nullable=False,
        index=True,
    )
    provider = Column(String(32), nullable=False)
    provider_subject = Column(String(256), nullable=False)
    email = Column(String(320), nullable=True)
    email_verified = Column(Boolean, nullable=False, default=False)
    created_at = Column(DateTime(timezone=True), nullable=False, default=utcnow)


class RefreshToken(Base):
    __tablename__ = "refresh_tokens"
    __table_args__ = (
        Index("ix_refresh_tokens_family_id", "family_id"),
        Index("ix_refresh_tokens_user_id", "user_id"),
    )

    id = Column(UUID(as_uuid=True), primary_key=True, default=uuid.uuid4)
    user_id = Column(UUID(as_uuid=True), ForeignKey("users.id", ondelete="CASCADE"), nullable=False)
    family_id = Column(UUID(as_uuid=True), nullable=False)
    token_hash = Column(String(64), nullable=False, unique=True)
    issued_at = Column(DateTime(timezone=True), nullable=False, default=utcnow)
    expires_at = Column(DateTime(timezone=True), nullable=False)
    revoked_at = Column(DateTime(timezone=True), nullable=True)
    replaced_by = Column(UUID(as_uuid=True), nullable=True)
    user_agent = Column(String(128), nullable=True)


class WeaponCatalog(Base):
    __tablename__ = "weapon_catalog"
    __table_args__ = (
        CheckConstraint("damage > 0", name="weapon_damage_pos"),
        CheckConstraint("fire_rate_ms > 0", name="weapon_fire_rate_pos"),
        CheckConstraint("mag_size > 0", name="weapon_mag_size_pos"),
        CheckConstraint("reload_ms > 0", name="weapon_reload_ms_pos"),
        CheckConstraint("unlock_level >= 1", name="weapon_unlock_level_pos"),
    )

    weapon_id = Column(String(32), primary_key=True)
    display_name = Column(String(64), nullable=False)
    damage = Column(Integer, nullable=False)
    fire_rate_ms = Column(Integer, nullable=False)
    mag_size = Column(Integer, nullable=False)
    reload_ms = Column(Integer, nullable=False)
    unlock_level = Column(Integer, nullable=False, default=1)
    category = Column(String(32), nullable=False, default="sidearm")
    description = Column(String(256), nullable=False, default="")
    unlock_type = Column(String(32), nullable=False, default="level")
    unlock_cost_coins = Column(Integer, nullable=False, default=0)
    rarity = Column(String(24), nullable=False, default="common")
    is_available = Column(Boolean, nullable=False, default=True)


class UserLoadout(Base):
    __tablename__ = "user_loadouts"
    __table_args__ = (
        CheckConstraint("slot_index >= 1 AND slot_index <= 3", name="loadout_slot_range"),
        UniqueConstraint("user_id", "slot_index", name="uq_user_loadouts_user_slot"),
    )

    id = Column(UUID(as_uuid=True), primary_key=True, default=uuid.uuid4)
    user_id = Column(
        UUID(as_uuid=True),
        ForeignKey("users.id", ondelete="CASCADE"),
        nullable=False,
        index=True,
    )
    slot_index = Column(Integer, nullable=False)
    weapon_id = Column(String(32), ForeignKey("weapon_catalog.weapon_id"), nullable=False)
    tactical_item = Column(String(32), nullable=False, default="emp_grenade")
    skin_id = Column(String(64), nullable=False, default="default")


class Match(Base):
    __tablename__ = "matches"
    __table_args__ = (
        CheckConstraint("mode IN ('solo', 'ffa', 'teams')", name="matches_mode_valid"),
        Index("ix_matches_started_at", "started_at"),
    )

    id = Column(UUID(as_uuid=True), primary_key=True, default=uuid.uuid4)
    mode = Column(String(16), nullable=False)
    room_code = Column(String(6), nullable=True)
    winner_team = Column(String(16), nullable=True)
    mvp_user_id = Column(
        UUID(as_uuid=True),
        ForeignKey("users.id", ondelete="SET NULL"),
        nullable=True,
    )
    duration_s = Column(Integer, nullable=False, default=0)
    started_at = Column(DateTime(timezone=True), nullable=False, default=utcnow)
    ended_at = Column(DateTime(timezone=True), nullable=True)


class MatchStat(Base):
    __tablename__ = "match_stats"
    __table_args__ = (
        CheckConstraint("shots_hit <= shots_fired", name="match_stats_hits_le_fired"),
        CheckConstraint(
            "kills >= 0 AND deaths >= 0 AND shots_fired >= 0 AND shots_hit >= 0",
            name="match_stats_nonneg",
        ),
        UniqueConstraint("match_id", "user_id", name="uq_match_stats_match_user"),
        Index("ix_match_stats_user_id", "user_id"),
    )

    id = Column(UUID(as_uuid=True), primary_key=True, default=uuid.uuid4)
    match_id = Column(
        UUID(as_uuid=True),
        ForeignKey("matches.id", ondelete="CASCADE"),
        nullable=False,
    )
    user_id = Column(UUID(as_uuid=True), ForeignKey("users.id", ondelete="CASCADE"), nullable=False)
    team_id = Column(String(16), nullable=False, default="none")
    kills = Column(Integer, nullable=False, default=0)
    deaths = Column(Integer, nullable=False, default=0)
    shots_fired = Column(Integer, nullable=False, default=0)
    shots_hit = Column(Integer, nullable=False, default=0)
    xp_awarded = Column(Integer, nullable=False, default=0)
    flagged = Column(Boolean, nullable=False, default=False)


class PlayerInventory(Base):
    __tablename__ = "player_inventory"
    __table_args__ = (
        CheckConstraint("item_type IN ('weapon', 'tactical', 'skin')", name="inv_item_type_valid"),
        UniqueConstraint("user_id", "item_type", "item_id", name="uq_player_inventory_user_item"),
        Index("ix_player_inventory_user_id", "user_id"),
    )

    id = Column(UUID(as_uuid=True), primary_key=True, default=uuid.uuid4)
    user_id = Column(UUID(as_uuid=True), ForeignKey("users.id", ondelete="CASCADE"), nullable=False)
    item_type = Column(String(16), nullable=False)
    item_id = Column(String(64), nullable=False)
    source = Column(String(32), nullable=False, default="progression")
    acquired_at = Column(DateTime(timezone=True), nullable=False, default=utcnow)


class PlayerReward(Base):
    __tablename__ = "player_rewards"
    __table_args__ = (
        CheckConstraint("status IN ('pending', 'claimed')", name="reward_status_valid"),
        UniqueConstraint(
            "user_id",
            "source_type",
            "source_id",
            name="uq_player_rewards_idempotent",
        ),
        Index("ix_player_rewards_user_status", "user_id", "status"),
    )

    id = Column(UUID(as_uuid=True), primary_key=True, default=uuid.uuid4)
    user_id = Column(UUID(as_uuid=True), ForeignKey("users.id", ondelete="CASCADE"), nullable=False)
    source_type = Column(String(32), nullable=False)  # match, level_up, challenge
    source_id = Column(String(64), nullable=False)
    reward_type = Column(String(32), nullable=False)  # xp_coins, unlock_item
    reward_payload_json = Column(Text, nullable=False, default="{}")
    status = Column(String(16), nullable=False, default="pending")
    created_at = Column(DateTime(timezone=True), nullable=False, default=utcnow)
    claimed_at = Column(DateTime(timezone=True), nullable=True)


class PurchaseTransaction(Base):
    __tablename__ = "purchase_transactions"
    __table_args__ = (
        CheckConstraint("platform IN ('apple', 'google', 'sandbox')", name="iap_platform_valid"),
        CheckConstraint(
            "status IN ('created','pending','verification','granted',"
            "'cancelled','failed','rejected','refunded','revoked')",
            name="iap_status_valid",
        ),
        UniqueConstraint("platform", "store_transaction_id", name="uq_purchase_platform_tx"),
        Index("ix_purchase_transactions_user_id", "user_id"),
    )

    id = Column(UUID(as_uuid=True), primary_key=True, default=uuid.uuid4)
    user_id = Column(UUID(as_uuid=True), ForeignKey("users.id", ondelete="CASCADE"), nullable=False)
    platform = Column(String(16), nullable=False)
    product_id = Column(String(128), nullable=False)
    store_transaction_id = Column(String(128), nullable=False)
    purchase_token_hash = Column(String(64), nullable=False)
    status = Column(String(24), nullable=False, default="created")
    raw_status_reason = Column(String(256), nullable=True)
    created_at = Column(DateTime(timezone=True), nullable=False, default=utcnow)
    verified_at = Column(DateTime(timezone=True), nullable=True)
    updated_at = Column(DateTime(timezone=True), nullable=False, default=utcnow, onupdate=utcnow)


class PlayerEntitlement(Base):
    __tablename__ = "player_entitlements"
    __table_args__ = (
        UniqueConstraint("user_id", "product_id", name="uq_player_entitlement_user_product"),
        Index("ix_player_entitlements_user_id", "user_id"),
    )

    id = Column(UUID(as_uuid=True), primary_key=True, default=uuid.uuid4)
    user_id = Column(UUID(as_uuid=True), ForeignKey("users.id", ondelete="CASCADE"), nullable=False)
    product_id = Column(String(128), nullable=False)
    transaction_id = Column(
        UUID(as_uuid=True),
        ForeignKey("purchase_transactions.id", ondelete="SET NULL"),
        nullable=True,
    )
    active = Column(Boolean, nullable=False, default=True)
    granted_at = Column(DateTime(timezone=True), nullable=False, default=utcnow)
    revoked_at = Column(DateTime(timezone=True), nullable=True)


class LeaderboardScore(Base):
    __tablename__ = "leaderboard_scores"

    user_id = Column(
        UUID(as_uuid=True),
        ForeignKey("users.id", ondelete="CASCADE"),
        primary_key=True,
    )
    global_score = Column(BigInteger, nullable=False, default=0)
    matches_played = Column(Integer, nullable=False, default=0)
    updated_at = Column(DateTime(timezone=True), nullable=False, default=utcnow, onupdate=utcnow)
