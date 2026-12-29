import hashlib
import json
from typing import Annotated, Any

from fastapi import APIRouter, Depends, Request, Response
from sqlalchemy.ext.asyncio import AsyncSession

from app.deps import Clock, get_clock, get_current_user, get_db_session
from app.domain.economy import WEAPON_METADATA
from app.repositories.match_repo import MatchRepository
from app.services.economy_service import EconomyService

router = APIRouter(prefix="/v1/weapons", tags=["Weapons"])


@router.get("", summary="Get server-authoritative weapon catalog (ETag supported)")
async def list_weapons(
    request: Request,
    response: Response,
    db: Annotated[AsyncSession, Depends(get_db_session)],
) -> Any:
    rows = await MatchRepository(db).get_weapon_catalog()
    items = []
    for w in rows:
        meta = WEAPON_METADATA.get(w.weapon_id, {})
        items.append(
            {
                "weapon_id": w.weapon_id,
                "display_name": w.display_name,
                "damage": w.damage,
                "fire_rate_ms": w.fire_rate_ms,
                "mag_size": w.mag_size,
                "reload_ms": w.reload_ms,
                "unlock_level": w.unlock_level,
                "category": getattr(w, "category", meta.get("category", "sidearm")),
                "description": getattr(w, "description", meta.get("description", "")),
                "unlock_type": getattr(w, "unlock_type", meta.get("unlock_type", "level")),
                "unlock_cost_coins": getattr(
                    w,
                    "unlock_cost_coins",
                    meta.get("unlock_cost_coins", 0),
                ),
                "rarity": getattr(w, "rarity", meta.get("rarity", "common")),
                "is_available": getattr(w, "is_available", True),
            }
        )
    etag = f'"{hashlib.sha256(json.dumps(items, sort_keys=True).encode()).hexdigest()[:16]}"'
    if request.headers.get("If-None-Match") == etag:
        return Response(
            status_code=304,
            headers={"ETag": etag, "Cache-Control": "public, max-age=300"},
        )
    response.headers["ETag"] = etag
    response.headers["Cache-Control"] = "public, max-age=300"
    return {"weapons": items}


@router.post("/{weapon_id}/unlock", summary="Unlock a weapon via player level or soft currency")
async def unlock_weapon(
    weapon_id: str,
    user: Annotated[Any, Depends(get_current_user)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    return await EconomyService(db).unlock_weapon(user, weapon_id, clock.now())
