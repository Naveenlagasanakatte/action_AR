import ipaddress
import uuid
from collections.abc import AsyncGenerator
from datetime import UTC, datetime
from typing import Annotated, cast

import jwt
from fastapi import Depends, Request
from fastapi.security import HTTPAuthorizationCredentials, HTTPBearer
from sqlalchemy.ext.asyncio import AsyncSession

from app.config import Settings
from app.db.models import User
from app.errors import ApiError, ErrorCode
from app.logging_config import user_id_ctx
from app.repositories.auth_repo import AuthRepository
from app.repositories.match_repo import MatchRepository
from app.repositories.room_repo import RedisRoomRepository
from app.services.auth_service import AuthService
from app.services.match_service import MatchService
from app.services.rate_limiter import RateLimiter
from app.services.room_service import RoomService

bearer_scheme = HTTPBearer(auto_error=False)


class Clock:
    def now(self) -> datetime:
        return datetime.now(UTC)


def get_clock(request: Request) -> Clock:
    return getattr(request.app.state, "clock", Clock())


def get_settings_dep(request: Request) -> Settings:
    return cast(Settings, request.app.state.settings)


def get_client_ip(request: Request) -> str:
    settings: Settings = request.app.state.settings
    peer_ip = request.client.host if request.client else "127.0.0.1"
    xff = request.headers.get("X-Forwarded-For")
    if xff:
        try:
            peer = ipaddress.ip_address(peer_ip)
            trusted = [ipaddress.ip_network(
                n.strip(),
                strict=False,
            ) for n in settings.trusted_proxies.split(",") if n.strip()]
            if any(peer in net for net in trusted):
                return xff.split(",")[0].strip()
        except ValueError:
            pass
    return peer_ip


async def get_db_session(request: Request) -> AsyncGenerator[AsyncSession, None]:
    maker = request.app.state.session_maker
    async with maker() as session:
        try:
            yield session
            await session.commit()
        except Exception:
            await session.rollback()
            raise


async def get_auth_service(
    request: Request,
    db: Annotated[AsyncSession, Depends(get_db_session)],
) -> AuthService:
    return AuthService(
        AuthRepository(db),
        request.app.state.access_tokens,
        request.app.state.settings,
        request.app.state.identity_verifiers,
    )


async def get_room_service(
    request: Request,
    db: Annotated[AsyncSession, Depends(get_db_session)],
) -> RoomService:
    room_repo = getattr(request.app.state, "room_repo", None)
    if room_repo is None:
        room_repo = RedisRoomRepository(
            request.app.state.redis,
            request.app.state.settings.room_max_ttl_seconds,
        )
    return RoomService(
        room_repo,
        MatchRepository(db),
        request.app.state.match_directory,
        request.app.state.ticket_service,
        request.app.state.settings,
    )


async def get_match_service(
    request: Request,
    db: Annotated[AsyncSession, Depends(get_db_session)],
) -> MatchService:
    redis_client = getattr(request.app.state, "redis", None)
    room_repo = getattr(request.app.state, "room_repo", None)
    if room_repo is None and redis_client is not None:
        room_repo = RedisRoomRepository(
            redis_client,
            request.app.state.settings.room_max_ttl_seconds,
        )
    return MatchService(
        MatchRepository(db),
        room_repo,
        request.app.state.settings,
        redis_client=redis_client,
    )


def get_rate_limiter(request: Request) -> RateLimiter:
    return cast(RateLimiter, request.app.state.rate_limiter)


async def get_current_user(
    request: Request,
    creds: Annotated[HTTPAuthorizationCredentials | None, Depends(bearer_scheme)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> User:
    if creds is None or not creds.credentials:
        raise ApiError(401, ErrorCode.UNAUTHORIZED, "Unauthorized", "Missing Bearer token.")
    try:
        claims = request.app.state.access_tokens.decode(creds.credentials, clock.now())
        uid = uuid.UUID(claims["sub"])
    except jwt.ExpiredSignatureError as exc:
        raise ApiError(
            401,
            ErrorCode.TOKEN_EXPIRED,
            "Token Expired",
            "Access token expired.",
        ) from exc
    except Exception as exc:
        raise ApiError(
            401,
            ErrorCode.UNAUTHORIZED,
            "Invalid Token",
            "Access token is invalid.",
        ) from exc

    user = await AuthRepository(db).get_user(uid)
    if user is None or user.deleted_at is not None:
        raise ApiError(
            401,
            ErrorCode.UNAUTHORIZED,
            "Account Unavailable",
            "User account does not exist or was deleted.",
        )

    user_id_ctx.set(str(user.id))
    return user
