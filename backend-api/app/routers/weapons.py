import hashlib
import json

from fastapi import APIRouter, Depends, Request, Response
from sqlalchemy.ext.asyncio import AsyncSession

from app.deps import get_db_session
from app.repositories.match_repo import MatchRepository

router = APIRouter(prefix="/v1/weapons", tags=["Weapons"])


@router.get("", summary="Get server-authoritative weapon catalog (ETag supported)")
async def list_weapons(
    request: Request,
    response: Response,
    db: AsyncSession = Depends(get_db_session),
):
    rows = await MatchRepository(db).get_weapon_catalog()
    items = [
        {
            "weapon_id": w.weapon_id,
            "display_name": w.display_name,
            "damage": w.damage,
            "fire_rate_ms": w.fire_rate_ms,
            "mag_size": w.mag_size,
            "reload_ms": w.reload_ms,
            "unlock_level": w.unlock_level,
        }
        for w in rows
    ]
    etag = f'"{hashlib.sha256(json.dumps(items, sort_keys=True).encode()).hexdigest()[:16]}"'
    if request.headers.get("If-None-Match") == etag:
        return Response(status_code=304, headers={"ETag": etag, "Cache-Control": "public, max-age=300"})
    response.headers["ETag"] = etag
    response.headers["Cache-Control"] = "public, max-age=300"
    return {"weapons": items}
