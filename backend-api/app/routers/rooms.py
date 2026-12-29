from typing import Annotated, Any, Literal

from fastapi import APIRouter, Depends, Query, Response
from pydantic import BaseModel, ConfigDict, Field

from app.deps import (
    Clock,
    get_clock,
    get_current_user,
    get_rate_limiter,
    get_room_service,
    get_settings_dep,
)
from app.errors import ApiError, ErrorCode
from app.services.rate_limiter import RateLimiter
from app.services.room_service import RoomService

router = APIRouter(prefix="/v1/rooms", tags=["Rooms"])


class CreateRoomRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    mode: Literal["ffa", "teams"]
    network_mode: Literal["cloud", "lan"] = "cloud"
    capacity: int = Field(default=4, ge=2, le=6)


class ReadyRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    ready: bool


@router.post("", summary="Create a multiplayer room")
async def create_room(
    body: CreateRoomRequest,
    user: Annotated[Any, Depends(get_current_user)],
    svc: Annotated[RoomService, Depends(get_room_service)],
    limiter: Annotated[RateLimiter, Depends(get_rate_limiter)],
    clock: Annotated[Clock, Depends(get_clock)],
    settings: Annotated[Any, Depends(get_settings_dep)],
) -> dict[str, Any]:
    rl = await limiter.check(f"room_create:{user.id}", settings.rate_limit_room_create_per_min, 60)
    if not rl.allowed:
        raise ApiError(
            429,
            ErrorCode.RATE_LIMITED,
            "Rate Limited",
            "Too many room creations.",
            headers={"Retry-After": str(rl.retry_after_s)},
        )
    return await svc.create_room(
        str(user.id),
        user.display_name,
        body.mode,
        body.network_mode,
        body.capacity,
        clock.now(),
    )


@router.post("/{code}/join", summary="Join a room by 6-char code")
async def join_room(
    code: str,
    user: Annotated[Any, Depends(get_current_user)],
    svc: Annotated[RoomService, Depends(get_room_service)],
    limiter: Annotated[RateLimiter, Depends(get_rate_limiter)],
    clock: Annotated[Clock, Depends(get_clock)],
    settings: Annotated[Any, Depends(get_settings_dep)],
) -> dict[str, Any]:
    rl = await limiter.check(f"room_join:{user.id}", settings.rate_limit_room_join_per_min, 60)
    if not rl.allowed:
        raise ApiError(
            429,
            ErrorCode.RATE_LIMITED,
            "Rate Limited",
            "Too many join attempts.",
            headers={"Retry-After": str(rl.retry_after_s)},
        )
    return await svc.join_room(code, str(user.id), user.display_name, clock.now())


@router.get("/{code}", summary="Get room view (full for members, limited preview for non-members)")
async def get_room(
    code: str,
    user: Annotated[Any, Depends(get_current_user)],
    svc: Annotated[RoomService, Depends(get_room_service)],
    limiter: Annotated[RateLimiter, Depends(get_rate_limiter)],
    clock: Annotated[Clock, Depends(get_clock)],
    settings: Annotated[Any, Depends(get_settings_dep)],
) -> dict[str, Any]:
    rl = await limiter.check(f"room_get:{user.id}", settings.rate_limit_room_get_per_min, 60)
    if not rl.allowed:
        raise ApiError(
            429,
            ErrorCode.RATE_LIMITED,
            "Rate Limited",
            "Too many room lookups.",
            headers={"Retry-After": str(rl.retry_after_s)},
        )
    try:
        return await svc.get_room_view(code, str(user.id), clock.now())
    except ApiError as exc:
        if exc.status_code == 404:
            rl404 = await limiter.check(
                f"room_404:{user.id}",
                settings.rate_limit_room_404_per_min,
                60,
            )
            if not rl404.allowed:
                raise ApiError(
                    429,
                    ErrorCode.RATE_LIMITED,
                    "Rate Limited",
                    "Too many invalid room lookups.",
                    headers={"Retry-After": str(rl404.retry_after_s)},
                ) from exc
        raise


@router.post("/{code}/leave", summary="Leave room (promotes host or closes if empty)")
async def leave_room(
    code: str,
    user: Annotated[Any, Depends(get_current_user)],
    svc: Annotated[RoomService, Depends(get_room_service)],
) -> dict[str, Any]:
    return await svc.leave_room(code, str(user.id))


@router.post("/{code}/ready", summary="Set player ready state")
async def set_ready(
    code: str,
    body: ReadyRequest,
    user: Annotated[Any, Depends(get_current_user)],
    svc: Annotated[RoomService, Depends(get_room_service)],
) -> dict[str, Any]:
    return await svc.set_ready(code, str(user.id), body.ready)


@router.post("/{code}/start", summary="Start match (host only) and issue EdDSA tickets")
async def start_room(
    code: str,
    user: Annotated[Any, Depends(get_current_user)],
    svc: Annotated[RoomService, Depends(get_room_service)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    return await svc.start_room(code, str(user.id), clock.now())


@router.get("/{code}/ticket", summary="Re-issue EdDSA match ticket for active room member")
async def get_ticket(
    code: str,
    user: Annotated[Any, Depends(get_current_user)],
    svc: Annotated[RoomService, Depends(get_room_service)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    return await svc.get_ticket(code, str(user.id), clock.now())


@router.get("/{code}/qr", summary="Get room QR deep link JSON or SVG")
async def get_qr(
    code: str,
    svc: Annotated[RoomService, Depends(get_room_service)],
    settings: Annotated[Any, Depends(get_settings_dep)],
    format: Annotated[Literal["json", "svg"], Query()] = "json",
) -> Any:
    mime, content = await svc.get_qr(code, format)
    if mime == "image/svg+xml":
        return Response(content=content, media_type=mime)
    clean_code = content.split("?c=")[-1]
    return {
        "payload": content,
        "web_fallback": f"{settings.public_base_url.rstrip('/')}/j/{clean_code}",
    }
