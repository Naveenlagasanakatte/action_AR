import re
import uuid
from typing import Annotated, Any, Literal

from fastapi import APIRouter, Depends
from pydantic import BaseModel, ConfigDict, Field
from sqlalchemy.ext.asyncio import AsyncSession

from app.deps import Clock, get_auth_service, get_clock, get_current_user, get_db_session
from app.domain.display_name import validate_display_name
from app.domain.progression import compute_progression, derive_unlocked_weapons
from app.errors import ApiError, ErrorCode
from app.repositories.match_repo import MatchRepository
from app.services.auth_service import AuthService
from app.services.economy_service import EconomyService

router = APIRouter(prefix="/v1/me", tags=["Player"])
_SKIN_RE = re.compile(r"^[a-z0-9_]{1,64}$")


class UpdateProfileRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    display_name: str = Field(min_length=1, max_length=32)


class ClaimRewardRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    reward_id: uuid.UUID


class PutLoadoutRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    weapon_id: str = Field(min_length=1, max_length=32)
    tactical_item: Literal["emp_grenade", "rocket", "shield_boost"] = "emp_grenade"
    skin_id: str = Field(default="default", min_length=1, max_length=64)


@router.get("", summary="Get current player profile")
async def get_me(user: Annotated[Any, Depends(get_current_user)]) -> dict[str, Any]:
    return {
        "id": str(user.id),
        "display_name": user.display_name,
        "auth_provider": user.auth_provider,
        "xp": user.xp,
        "coins": user.coins,
    }


@router.patch("", summary="Update display name")
async def patch_me(
    body: UpdateProfileRequest,
    user: Annotated[Any, Depends(get_current_user)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    try:
        user.display_name = validate_display_name(body.display_name)
    except ValueError as exc:
        raise ApiError(422, ErrorCode.VALIDATION_ERROR, "Invalid Display Name", str(exc)) from exc
    user.updated_at = clock.now()
    return {"id": str(user.id), "display_name": user.display_name}


@router.delete("", summary="Delete and anonymize current account (App Store / Play requirement)")
async def delete_me(
    user: Annotated[Any, Depends(get_current_user)],
    svc: Annotated[AuthService, Depends(get_auth_service)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    await svc.delete_me(user.id, clock.now())
    return {"deleted": True}


@router.get("/progression", summary="Get XP, level, and derived unlocked weapons")
async def get_progression(
    user: Annotated[Any, Depends(get_current_user)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
) -> dict[str, Any]:
    prog = compute_progression(user.xp)
    catalog = await MatchRepository(db).get_weapon_catalog()
    unlocked = derive_unlocked_weapons(prog.level, [(w.weapon_id, w.unlock_level) for w in catalog])
    return {
        "xp": prog.xp,
        "level": prog.level,
        "xp_into_level": prog.xp_into_level,
        "xp_for_next": prog.xp_for_next,
        "unlocked_weapon_ids": unlocked,
    }


@router.get("/stats", summary="Get aggregated match statistics")
async def get_stats(
    user: Annotated[Any, Depends(get_current_user)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
) -> dict[str, Any]:
    return await MatchRepository(db).get_user_stats_aggregate(user.id)


@router.get("/profile", summary="Get full player profile, progression, inventory, and stats")
async def get_profile(
    user: Annotated[Any, Depends(get_current_user)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    prog = compute_progression(user.xp)
    eco = EconomyService(db)
    inv = await eco.get_inventory(user, clock.now())
    stats = await MatchRepository(db).get_user_stats_aggregate(user.id)
    rewards = await eco.list_rewards(user.id)
    pending_count = sum(1 for r in rewards if r["status"] == "pending")
    return {
        "id": str(user.id),
        "username": user.display_name,
        "level": prog.level,
        "xp": prog.xp,
        "xp_into_level": prog.xp_into_level,
        "xp_for_next": prog.xp_for_next,
        "coins": user.coins,
        "active_loadout_slot": getattr(user, "active_loadout_slot", 1),
        "pending_rewards_count": pending_count,
        "unlocked_weapons": inv["weapons"],
        "unlocked_tacticals": inv["tacticals"],
        "unlocked_skins": inv["skins"],
        "stats": stats,
        "created_at": user.created_at.isoformat(),
    }


@router.get("/inventory", summary="Get player's owned weapons, tacticals, and skins")
async def get_inventory(
    user: Annotated[Any, Depends(get_current_user)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    return await EconomyService(db).get_inventory(user, clock.now())


@router.get("/rewards", summary="List player progression and match rewards")
async def list_rewards(
    user: Annotated[Any, Depends(get_current_user)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
) -> dict[str, Any]:
    return {"rewards": await EconomyService(db).list_rewards(user.id)}


@router.post("/rewards/claim", summary="Claim a pending reward idempotently")
async def claim_reward(
    body: ClaimRewardRequest,
    user: Annotated[Any, Depends(get_current_user)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    return await EconomyService(db).claim_reward(user, body.reward_id, clock.now())


@router.get("/loadouts", summary="Get all 3 player loadout slots")
async def list_loadouts(
    user: Annotated[Any, Depends(get_current_user)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
) -> dict[str, Any]:
    repo = MatchRepository(db)
    slots = []
    for slot in (1, 2, 3):
        row = await repo.get_loadout(user.id, slot)
        if row is None:
            slots.append({
                "slot_index": slot,
                "weapon_id": "pistol",
                "tactical_item": "emp_grenade",
                "skin_id": "default",
            })
        else:
            slots.append({
                "slot_index": row.slot_index,
                "weapon_id": row.weapon_id,
                "tactical_item": row.tactical_item,
                "skin_id": row.skin_id,
            })
    return {"active_slot": getattr(user, "active_loadout_slot", 1), "loadouts": slots}


@router.get("/loadouts/current", summary="Get active loadout")
async def get_current_loadout(
    user: Annotated[Any, Depends(get_current_user)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
) -> dict[str, Any]:
    slot = getattr(user, "active_loadout_slot", 1)
    row = await MatchRepository(db).get_loadout(user.id, slot)
    if row is None:
        return {
            "slot_index": slot,
            "weapon_id": "pistol",
            "tactical_item": "emp_grenade",
            "skin_id": "default",
        }
    return {
        "slot_index": row.slot_index,
        "weapon_id": row.weapon_id,
        "tactical_item": row.tactical_item,
        "skin_id": row.skin_id,
    }


@router.put("/loadouts/current", summary="Update active loadout with ownership validation")
async def put_current_loadout(
    body: PutLoadoutRequest,
    user: Annotated[Any, Depends(get_current_user)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    slot = getattr(user, "active_loadout_slot", 1)
    return await EconomyService(db).validate_and_save_loadout(
        user, slot, body.weapon_id, body.tactical_item, body.skin_id, clock.now()
    )


@router.get("/loadouts/{slot}", summary="Get loadout slot (1-3)")
async def get_loadout(
    slot: int,
    user: Annotated[Any, Depends(get_current_user)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
) -> dict[str, Any]:
    if not (1 <= slot <= 3):
        raise ApiError(422, ErrorCode.VALIDATION_ERROR, "Invalid Slot", "Slot must be 1..3.")
    row = await MatchRepository(db).get_loadout(user.id, slot)
    if row is None:
        return {
            "slot_index": slot,
            "weapon_id": "pistol",
            "tactical_item": "emp_grenade",
            "skin_id": "default",
        }
    return {
        "slot_index": row.slot_index,
        "weapon_id": row.weapon_id,
        "tactical_item": row.tactical_item,
        "skin_id": row.skin_id,
    }


@router.put("/loadouts/{slot}", summary="Update loadout slot (1-3)")
async def put_loadout(
    slot: int,
    body: PutLoadoutRequest,
    user: Annotated[Any, Depends(get_current_user)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    if not _SKIN_RE.match(body.skin_id):
        raise ApiError(
            422,
            ErrorCode.VALIDATION_ERROR,
            "Invalid Skin ID",
            "Invalid skin_id format.",
        )
    saved = await EconomyService(db).validate_and_save_loadout(
        user, slot, body.weapon_id, body.tactical_item, body.skin_id, clock.now()
    )
    return {
        "slot_index": saved["slot"],
        "weapon_id": saved["weapon_id"],
        "tactical_item": saved["tactical_item"],
        "skin_id": saved["skin_id"],
    }
