import uuid
from datetime import datetime, timezone

from sqlalchemy import (
    Boolean,
    CheckConstraint,
    Column,
    DateTime,
    ForeignKey,
    Index,
    Integer,
    String,
    UniqueConstraint,
)
from sqlalchemy.dialects.postgresql import UUID

from app.db.base import Base


def utcnow() -> datetime:
    return datetime.now(timezone.utc)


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
    created_at = Column(DateTime(timezone=True), nullable=False, default=utcnow)
    updated_at = Column(DateTime(timezone=True), nullable=False, default=utcnow, onupdate=utcnow)
    deleted_at = Column(DateTime(timezone=True), nullable=True)


class AuthIdentity(Base):
    __tablename__ = "auth_identities"
    __table_args__ = (
        UniqueConstraint("provider", "provider_subject", name="uq_auth_identities_provider_subject"),
    )

    id = Column(UUID(as_uuid=True), primary_key=True, default=uuid.uuid4)
    user_id = Column(UUID(as_uuid=True), ForeignKey("users.id", ondelete="CASCADE"), nullable=False, index=True)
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


class UserLoadout(Base):
    __tablename__ = "user_loadouts"
    __table_args__ = (
        CheckConstraint("slot_index >= 1 AND slot_index <= 3", name="loadout_slot_range"),
        UniqueConstraint("user_id", "slot_index", name="uq_user_loadouts_user_slot"),
    )

    id = Column(UUID(as_uuid=True), primary_key=True, default=uuid.uuid4)
    user_id = Column(UUID(as_uuid=True), ForeignKey("users.id", ondelete="CASCADE"), nullable=False, index=True)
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
    started_at = Column(DateTime(timezone=True), nullable=False, default=utcnow)
    ended_at = Column(DateTime(timezone=True), nullable=True)


class MatchStat(Base):
    __tablename__ = "match_stats"
    __table_args__ = (
        CheckConstraint("shots_hit <= shots_fired", name="match_stats_hits_le_fired"),
        CheckConstraint("kills >= 0 AND deaths >= 0 AND shots_fired >= 0 AND shots_hit >= 0", name="match_stats_nonneg"),
        UniqueConstraint("match_id", "user_id", name="uq_match_stats_match_user"),
        Index("ix_match_stats_user_id", "user_id"),
    )

    id = Column(UUID(as_uuid=True), primary_key=True, default=uuid.uuid4)
    match_id = Column(UUID(as_uuid=True), ForeignKey("matches.id", ondelete="CASCADE"), nullable=False)
    user_id = Column(UUID(as_uuid=True), ForeignKey("users.id", ondelete="CASCADE"), nullable=False)
    team_id = Column(String(16), nullable=False, default="none")
    kills = Column(Integer, nullable=False, default=0)
    deaths = Column(Integer, nullable=False, default=0)
    shots_fired = Column(Integer, nullable=False, default=0)
    shots_hit = Column(Integer, nullable=False, default=0)
    xp_awarded = Column(Integer, nullable=False, default=0)
    flagged = Column(Boolean, nullable=False, default=False)
