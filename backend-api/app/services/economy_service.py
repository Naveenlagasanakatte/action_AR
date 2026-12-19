import json
import uuid
from datetime import datetime
from typing import Any

from sqlalchemy import select
from sqlalchemy.ext.asyncio import AsyncSession

from app.db.models import PlayerInventory, PlayerReward, User, UserLoadout, WeaponCatalog
from app.domain.economy import (
    SKIN_CATALOG,
    TACTICAL_CATALOG,
    WEAPON_METADATA,
    level_up_coin_bonus,
)
from app.domain.progression import compute_progression
from app.errors import ApiError, ErrorCode


class EconomyService:
    def __init__(self, db: AsyncSession) -> None:
        self._db = db

    async def ensure_starter_inventory(self, user: User, now: datetime) -> None:
        """Idempotently grants Lv1 starter items (pistol, emp_grenade, default skin)."""
        existing = await self._get_inventory_set(user.id)
        starters = [("weapon", "pistol"), ("tactical", "emp_grenade"), ("skin", "default")]
        for item_type, item_id in starters:
            if (item_type, item_id) not in existing:
                self._db.add(
                    PlayerInventory(
                        id=uuid.uuid4(),
                        user_id=user.id,
                        item_type=item_type,
                        item_id=item_id,
                        source="starter",
                        acquired_at=now,
                    )
                )

    async def _get_inventory_set(self, user_id: uuid.UUID) -> set[tuple[str, str]]:
        rows = (
            await self._db.execute(
                select(
                    PlayerInventory.item_type,
                    PlayerInventory.item_id,
                ).where(PlayerInventory.user_id == user_id)
            )
        ).all()
        return {(r[0], r[1]) for r in rows}

    async def get_inventory(self, user: User, now: datetime) -> dict[str, Any]:
        await self.ensure_starter_inventory(user, now)
        rows = (
            await self._db.execute(
                select(PlayerInventory)
                    .where(PlayerInventory.user_id == user.id).order_by(PlayerInventory.acquired_at)
            )
        ).scalars().all()
        weapons = [r.item_id for r in rows if r.item_type == "weapon"]
        tacticals = [r.item_id for r in rows if r.item_type == "tactical"]
        skins = [r.item_id for r in rows if r.item_type == "skin"]
        return {
            "weapons": weapons,
            "tacticals": tacticals,
            "skins": skins,
            "history": [
                {
                    "item_type": r.item_type,
                    "item_id": r.item_id,
                    "source": r.source,
                    "acquired_at": r.acquired_at.isoformat(),
                }
                for r in rows
            ],
        }

    async def unlock_weapon(self, user: User, weapon_id: str, now: datetime) -> dict[str, Any]:
        await self.ensure_starter_inventory(user, now)
        weapon = (
            await self._db.execute(select(WeaponCatalog)
                .where(WeaponCatalog.weapon_id == weapon_id))
        ).scalar_one_or_none()
        if weapon is None or not weapon.is_available:
            raise ApiError(
                404,
                ErrorCode.NOT_FOUND,
                "Weapon Not Found",
                f"Unknown weapon '{weapon_id}'.",
            )

        owned = await self._get_inventory_set(user.id)
        if ("weapon", weapon_id) in owned:
            return {"weapon_id": weapon_id, "already_owned": True, "coins": user.coins}

        prog = compute_progression(user.xp)
        meta = WEAPON_METADATA.get(weapon_id, {})
        coin_cost = weapon.unlock_cost_coins or meta.get("unlock_cost_coins", 0)

        if prog.level >= weapon.unlock_level:
            source = "level"
        elif coin_cost > 0 and user.coins >= coin_cost:
            user.coins -= coin_cost
            source = "coins"
        else:
            raise ApiError(
                403,
                ErrorCode.FORBIDDEN,
                "Unlock Requirements Not Met",
                f"Requires level {weapon.unlock_level} or {coin_cost} coins.",
            )

        self._db.add(
            PlayerInventory(
                id=uuid.uuid4(),
                user_id=user.id,
                item_type="weapon",
                item_id=weapon_id,
                source=source,
                acquired_at=now,
            )
        )
        return {
            "weapon_id": weapon_id,
            "already_owned": False,
            "source": source,
            "coins": user.coins,
        }

    async def validate_and_save_loadout(
        self,
        user: User,
        slot: int,
        weapon_id: str,
        tactical_item: str,
        skin_id: str,
        now: datetime,
    ) -> dict[str, Any]:
        if not (1 <= slot <= 3):
            raise ApiError(422, ErrorCode.VALIDATION_ERROR, "Invalid Slot", "Slot must be 1..3.")
        if tactical_item not in TACTICAL_CATALOG:
            raise ApiError(
                422,
                ErrorCode.VALIDATION_ERROR,
                "Invalid Tactical",
                f"Unknown tactical '{tactical_item}'.",
            )
        if skin_id not in SKIN_CATALOG:
            raise ApiError(
                422,
                ErrorCode.VALIDATION_ERROR,
                "Invalid Skin",
                f"Unknown skin '{skin_id}'.",
            )

        await self.ensure_starter_inventory(user, now)
        owned = await self._get_inventory_set(user.id)
        prog = compute_progression(user.xp)

        weapon = (
            await self._db.execute(select(WeaponCatalog)
                .where(WeaponCatalog.weapon_id == weapon_id))
        ).scalar_one_or_none()
        if weapon is None:
            raise ApiError(
                422,
                ErrorCode.VALIDATION_ERROR,
                "Invalid Weapon",
                f"Unknown weapon '{weapon_id}'.",
            )

        # Level-unlocked weapons auto-qualify or must be in inventory
        if ("weapon", weapon_id) not in owned and prog.level < weapon.unlock_level:
            raise ApiError(
                403,
                ErrorCode.FORBIDDEN,
                "Weapon Locked",
                f"Weapon '{weapon_id}' is not owned.",
            )

        tac_spec = TACTICAL_CATALOG[tactical_item]
        if ("tactical", tactical_item) not in owned and prog.level < tac_spec.unlock_level:
            raise ApiError(
                403,
                ErrorCode.FORBIDDEN,
                "Tactical Locked",
                f"Tactical '{tactical_item}' is not owned.",
            )

        if ("skin", skin_id) not in owned:
            raise ApiError(
                403,
                ErrorCode.FORBIDDEN,
                "Skin Locked",
                f"Skin '{skin_id}' is not owned.",
            )

        row = (
            await self._db.execute(
                select(UserLoadout).where(
                    UserLoadout.user_id == user.id,
                    UserLoadout.slot_index == slot,
                )
            )
        ).scalar_one_or_none()
        if row is None:
            row = UserLoadout(
                id=uuid.uuid4(),
                user_id=user.id,
                slot_index=slot,
                weapon_id=weapon_id,
                tactical_item=tactical_item,
                skin_id=skin_id,
            )
            self._db.add(row)
        else:
            row.weapon_id = weapon_id
            row.tactical_item = tactical_item
            row.skin_id = skin_id
        user.active_loadout_slot = slot
        return {
            "slot": slot,
            "weapon_id": weapon_id,
            "tactical_item": tactical_item,
            "skin_id": skin_id,
        }

    async def grant_idempotent_reward(
        self,
        user_id: uuid.UUID,
        source_type: str,
        source_id: str,
        reward_type: str,
        payload: dict[str, Any],
        now: datetime,
        auto_claim: bool = False,
    ) -> PlayerReward | None:
        existing = (
            await self._db.execute(
                select(PlayerReward).where(
                    PlayerReward.user_id == user_id,
                    PlayerReward.source_type == source_type,
                    PlayerReward.source_id == source_id,
                )
            )
        ).scalar_one_or_none()
        if existing is not None:
            return None

        rw = PlayerReward(
            id=uuid.uuid4(),
            user_id=user_id,
            source_type=source_type,
            source_id=source_id,
            reward_type=reward_type,
            reward_payload_json=json.dumps(payload),
            status="claimed" if auto_claim else "pending",
            created_at=now,
            claimed_at=now if auto_claim else None,
        )
        self._db.add(rw)
        return rw

    async def list_rewards(self, user_id: uuid.UUID) -> list[dict[str, Any]]:
        rows = (
            await self._db.execute(
                select(PlayerReward)
                    .where(PlayerReward.user_id == user_id).order_by(PlayerReward.created_at.desc())
            )
        ).scalars().all()
        return [
            {
                "id": str(r.id),
                "source_type": r.source_type,
                "source_id": r.source_id,
                "reward_type": r.reward_type,
                "payload": json.loads(r.reward_payload_json or "{}"),
                "status": r.status,
                "created_at": r.created_at.isoformat(),
                "claimed_at": r.claimed_at.isoformat() if r.claimed_at else None,
            }
            for r in rows
        ]

    async def claim_reward(self, user: User, reward_id: uuid.UUID, now: datetime) -> dict[str, Any]:
        rw = (
            await self._db.execute(
                select(PlayerReward)
                .where(PlayerReward.id == reward_id, PlayerReward.user_id == user.id)
                .with_for_update()
            )
        ).scalar_one_or_none()
        if rw is None:
            raise ApiError(404, ErrorCode.NOT_FOUND, "Reward Not Found", "Unknown reward_id.")
        if rw.status == "claimed":
            return {
                "reward_id": str(rw.id),
                "already_claimed": True,
                "coins": user.coins,
                "xp": user.xp,
            }

        payload = json.loads(rw.reward_payload_json or "{}")
        user.xp += max(0, int(payload.get("xp", 0)))
        user.coins += max(0, int(payload.get("coins", 0)))
        rw.status = "claimed"
        rw.claimed_at = now
        return {
            "reward_id": str(rw.id),
            "already_claimed": False,
            "coins": user.coins,
            "xp": user.xp,
        }

    async def process_level_ups(
        self,
        user: User,
        old_xp: int,
        new_xp: int,
        now: datetime,
    ) -> list[int]:
        old_lvl = compute_progression(old_xp).level
        new_lvl = compute_progression(new_xp).level
        unlocked_levels: list[int] = []
        if new_lvl <= old_lvl:
            return unlocked_levels

        await self.ensure_starter_inventory(user, now)
        owned = await self._get_inventory_set(user.id)
        catalog = (await self._db.execute(select(WeaponCatalog))).scalars().all()

        for lvl in range(old_lvl + 1, new_lvl + 1):
            unlocked_levels.append(lvl)
            bonus_coins = level_up_coin_bonus(lvl)
            await self.grant_idempotent_reward(
                user.id,
                "level_up",
                f"lvl_{lvl}",
                "xp_coins",
                {"coins": bonus_coins, "level": lvl},
                now,
                auto_claim=False,
            )
            for w in catalog:
                if w.unlock_level <= lvl and ("weapon", w.weapon_id) not in owned:
                    self._db.add(
                        PlayerInventory(
                            id=uuid.uuid4(),
                            user_id=user.id,
                            item_type="weapon",
                            item_id=w.weapon_id,
                            source="level",
                            acquired_at=now,
                        )
                    )
                    owned.add(("weapon", w.weapon_id))
            for tac_id, tac in TACTICAL_CATALOG.items():
                if tac.unlock_level <= lvl and ("tactical", tac_id) not in owned:
                    self._db.add(
                        PlayerInventory(
                            id=uuid.uuid4(),
                            user_id=user.id,
                            item_type="tactical",
                            item_id=tac_id,
                            source="level",
                            acquired_at=now,
                        )
                    )
                    owned.add(("tactical", tac_id))
        return unlocked_levels
