import re
from typing import Literal

from fastapi import APIRouter, Depends
from pydantic import BaseModel, ConfigDict, Field
from sqlalchemy.ext.asyncio import AsyncSession

from app.deps import Clock, get_auth_service, get_clock, get_current_user, get_db_session
from app.domain.display_name import validate_display_name
from app.domain.progression import compute_progression, derive_unlocked_weapons
from app.errors import ApiError, ErrorCode
from app.repositories.match_repo import MatchRepository
from app.services.auth_service import AuthService

router = APIRouter(prefix="/v1/me", tags=["Player"])
_SKIN_RE = re.compile(r"^[a-z0-9_]{1,64}$")


class UpdateProfileRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    display_name: str = Field(min_length=1, max_length=32)


class PutLoadoutRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    weapon_id: str = Field(min_length=1, max_length=32)
    tactical_item: Literal["emp_grenade", "rocket", "shield_boost"] = "emp_grenade"
    skin_id: str = Field(default="default", min_length=1, max_length=64)


@router.get("", summary="Get current player profile")
async def get_me(user=Depends(get_current_user)) -> dict:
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
    user=Depends(get_current_user),
    clock: Clock = Depends(get_clock),
) -> dict:
    try:
        user.display_name = validate_display_name(body.display_name)
    except ValueError as exc:
        raise ApiError(422, ErrorCode.VALIDATION_ERROR, "Invalid Display Name", str(exc)) from exc
    user.updated_at = clock.now()
    return {"id": str(user.id), "display_name": user.display_name}


@router.delete("", summary="Delete and anonymize current account (App Store / Play requirement)")
async def delete_me(
    user=Depends(get_current_user),
    svc: AuthService = Depends(get_auth_service),
    clock: Clock = Depends(get_clock),
) -> dict:
    await svc.delete_me(user.id, clock.now())
    return {"deleted": True}


@router.get("/progression", summary="Get XP, level, and derived unlocked weapons")
async def get_progression(
    user=Depends(get_current_user),
    db: AsyncSession = Depends(get_db_session),
) -> dict:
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
    user=Depends(get_current_user),
    db: AsyncSession = Depends(get_db_session),
) -> dict:
    return await MatchRepository(db).get_user_stats_aggregate(user.id)


@router.get("/loadouts/{slot}", summary="Get loadout slot (1-3)")
async def get_loadout(
    slot: int,
    user=Depends(get_current_user),
    db: AsyncSession = Depends(get_db_session),
) -> dict:
    if not (1 <= slot <= 3):
        raise ApiError(422, ErrorCode.VALIDATION_ERROR, "Invalid Slot", "Slot must be 1..3.")
    row = await MatchRepository(db).get_loadout(user.id, slot)
    if row is None:
        return {"slot_index": slot, "weapon_id": "pistol", "tactical_item": "emp_grenade", "skin_id": "default"}
    return {"slot_index": row.slot_index, "weapon_id": row.weapon_id, "tactical_item": row.tactical_item, "skin_id": row.skin_id}


@router.put("/loadouts/{slot}", summary="Update loadout slot (1-3)")
async def put_loadout(
    slot: int,
    body: PutLoadoutRequest,
    user=Depends(get_current_user),
    db: AsyncSession = Depends(get_db_session),
) -> dict:
    if not (1 <= slot <= 3):
        raise ApiError(422, ErrorCode.VALIDATION_ERROR, "Invalid Slot", "Slot must be 1..3.")
    if not _SKIN_RE.match(body.skin_id):
        raise ApiError(422, ErrorCode.VALIDATION_ERROR, "Invalid Skin ID", "Invalid skin_id format.")

    repo = MatchRepository(db)
    weapon = await repo.get_weapon(body.weapon_id)
    if weapon is None:
        raise ApiError(404, ErrorCode.NOT_FOUND, "Weapon Not Found", f"Unknown weapon '{body.weapon_id}'.")

    prog = compute_progression(user.xp)
    if weapon.unlock_level > prog.level:
        raise ApiError(403, ErrorCode.FORBIDDEN, "Weapon Locked", f"Weapon requires level {weapon.unlock_level}.")

    row = await repo.upsert_loadout(user.id, slot, body.weapon_id, body.tactical_item, body.skin_id)
    return {"slot_index": row.slot_index, "weapon_id": row.weapon_id, "tactical_item": row.tactical_item, "skin_id": row.skin_id}
