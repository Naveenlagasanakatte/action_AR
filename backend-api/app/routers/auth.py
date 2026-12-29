from typing import Annotated, Any, Literal

from fastapi import APIRouter, Depends, Request, Response
from pydantic import BaseModel, ConfigDict, Field

from app.deps import (
    Clock,
    get_auth_service,
    get_client_ip,
    get_clock,
    get_current_user,
    get_rate_limiter,
    get_settings_dep,
)
from app.errors import ApiError, ErrorCode
from app.services.auth_service import AuthService
from app.services.rate_limiter import RateLimiter

router = APIRouter(prefix="/v1/auth", tags=["Auth"])


class GuestAuthRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    platform: Literal["ios", "android", "editor"]
    app_version: str = Field(min_length=1, max_length=32)
    display_name: str | None = Field(default=None, max_length=32)


class RefreshRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    refresh_token: str = Field(min_length=16, max_length=256)


class ProviderAuthRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    provider: Literal["apple", "google_play_games", "fake"]
    credential: str = Field(min_length=4, max_length=4096)


@router.post("/guest", summary="Create anonymous guest account")
async def auth_guest(
    body: GuestAuthRequest,
    request: Request,
    response: Response,
    svc: Annotated[AuthService, Depends(get_auth_service)],
    limiter: Annotated[RateLimiter, Depends(get_rate_limiter)],
    clock: Annotated[Clock, Depends(get_clock)],
    settings: Annotated[Any, Depends(get_settings_dep)],
) -> dict[str, Any]:
    ip = get_client_ip(request)
    rl = await limiter.check(
        f"guest:ip:{ip}",
        settings.rate_limit_guest_per_min,
        60,
        fail_closed=True,
    )
    if not rl.allowed:
        raise ApiError(
            429, ErrorCode.RATE_LIMITED, "Rate Limited", "Too many guest registrations.",
            headers={
                "Retry-After": str(rl.retry_after_s),
                "RateLimit-Limit": str(rl.limit),
                "RateLimit-Remaining": "0",
            },
        )
    response.headers["RateLimit-Limit"] = str(rl.limit)
    response.headers["RateLimit-Remaining"] = str(rl.remaining)
    try:
        return await svc.guest_login(
            body.platform,
            body.display_name,
            request.headers.get("User-Agent"),
            clock.now(),
        )
    except ValueError as exc:
        raise ApiError(422, ErrorCode.VALIDATION_ERROR, "Invalid Display Name", str(exc)) from exc


@router.post("/refresh", summary="Rotate refresh token and issue new access JWT")
async def auth_refresh(
    body: RefreshRequest,
    request: Request,
    svc: Annotated[AuthService, Depends(get_auth_service)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    return await svc.refresh(body.refresh_token, request.headers.get("User-Agent"), clock.now())


@router.post("/logout", summary="Revoke refresh token family")
async def auth_logout(
    body: RefreshRequest,
    svc: Annotated[AuthService, Depends(get_auth_service)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    await svc.logout(body.refresh_token, clock.now())
    return {"logged_out": True}


@router.post("/link", summary="Link an external identity to current guest account")
async def auth_link(
    body: ProviderAuthRequest,
    user: Annotated[Any, Depends(get_current_user)],
    svc: Annotated[AuthService, Depends(get_auth_service)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    return await svc.link_identity(user.id, body.provider, body.credential, clock.now())


@router.post("/login", summary="Sign in with a previously linked identity")
async def auth_login(
    body: ProviderAuthRequest,
    request: Request,
    svc: Annotated[AuthService, Depends(get_auth_service)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    return await svc.login_identity(
        body.provider,
        body.credential,
        request.headers.get("User-Agent"),
        clock.now(),
    )
