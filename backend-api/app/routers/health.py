import asyncio
import time
from collections.abc import Awaitable, Callable
from typing import Any

from fastapi import APIRouter, Request, status
from fastapi.responses import JSONResponse

from app.config import Settings

router = APIRouter()


async def check_postgres(settings: Settings) -> bool:
    import asyncpg  # imported lazily for clean mocking in tests without native deps

    conn = await asyncio.wait_for(
        asyncpg.connect(dsn=settings.postgres_dsn, timeout=settings.readiness_timeout_s),
        timeout=settings.readiness_timeout_s,
    )
    try:
        await conn.execute("SELECT 1")
        return True
    finally:
        await conn.close()


async def check_redis(settings: Settings) -> bool:
    import redis.asyncio as aioredis

    client = aioredis.Redis(
        host=settings.redis_host,
        port=settings.redis_port,
        socket_connect_timeout=settings.readiness_timeout_s,
        socket_timeout=settings.readiness_timeout_s,
    )
    try:
        pong = await client.ping()
        return bool(pong)
    finally:
        await client.aclose()


@router.get("/health")
async def health(request: Request) -> dict[str, Any]:
    settings: Settings = request.app.state.settings
    started_at: float = request.app.state.started_at
    uptime_s = round(max(0.0, time.monotonic() - started_at), 3)
    return {
        "status": "ok",
        "version": settings.app_version,
        "uptime_s": uptime_s,
    }


@router.get("/ready")
async def ready(request: Request) -> JSONResponse:
    settings: Settings = request.app.state.settings
    pg_checker: Callable[[Settings], Awaitable[bool]] = request.app.state.check_postgres
    redis_checker: Callable[[Settings], Awaitable[bool]] = request.app.state.check_redis

    pg_ok = False
    redis_ok = False
    try:
        pg_ok = await pg_checker(settings)
    except Exception:
        pg_ok = False

    try:
        redis_ok = await redis_checker(settings)
    except Exception:
        redis_ok = False

    if pg_ok and redis_ok:
        return JSONResponse(
            status_code=status.HTTP_200_OK,
            content={"status": "ready", "postgres": True, "redis": True},
        )

    return JSONResponse(
        status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
        content={"status": "not_ready", "postgres": pg_ok, "redis": redis_ok},
    )
