from typing import Annotated, Any, cast

from fastapi import APIRouter, Depends, Request

from app.config import Settings
from app.deps import Clock, get_clock, get_settings_dep

router = APIRouter(tags=["Config"])


@router.get("/v1/config", summary="Get client configuration and server time")
async def get_config(
    settings: Annotated[Settings, Depends(get_settings_dep)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    return {
        "min_client_version": settings.min_client_version,
        "server_time": clock.now().isoformat(),
        "feature_flags": {
            "solo_enabled": True,
            "pvp_cloud_enabled": True,
            "pvp_lan_enabled": False,
        },
        "room_ttl_seconds": settings.room_ttl_seconds,
        "limits": {
            "ffa_min_players": 2,
            "ffa_max_players": 4,
            "teams_max_players": 6,
            "max_loadout_slots": 3,
        },
    }


@router.get("/.well-known/jwks.json", summary="Get EdDSA public JWKS for match tickets")
async def get_jwks(request: Request) -> dict[str, Any]:
    return cast(dict[str, Any], request.app.state.ticket_service.jwks())
