import logging
import pathlib
import time
import uuid
from collections.abc import AsyncIterator, Awaitable, Callable
from contextlib import asynccontextmanager
from typing import Any, cast

from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PrivateKey
from fastapi import FastAPI, Request, Response
from fastapi.exceptions import RequestValidationError

from app.config import Settings, get_settings
from app.db.session import create_engine_and_sessionmaker
from app.deps import Clock
from app.domain.tokens import AccessTokenService, MatchTicketService
from app.errors import (
    ApiError,
    ErrorCode,
    api_error_handler,
    problem_response,
    validation_error_handler,
)
from app.logging_config import configure_logging, request_id_ctx, user_id_ctx
from app.routers import (
    auth,
    config_routes,
    health,
    iap,
    leaderboards,
    matches,
    me,
    metrics,
    rooms,
    weapons,
)
from app.services.auth_service import (
    AppleIdentityVerifier,
    FakeIdentityVerifier,
    GooglePlayGamesIdentityVerifier,
)
from app.services.rate_limiter import RateLimiter
from app.services.room_service import StaticDirectory


def _load_ticket_service(cfg: Settings) -> MatchTicketService:
    priv: Ed25519PrivateKey | None = None
    if cfg.ticket_private_key_path and pathlib.Path(cfg.ticket_private_key_path).exists():
        raw = pathlib.Path(cfg.ticket_private_key_path).read_bytes()
        loaded = serialization.load_pem_private_key(raw, password=None)
        if not isinstance(loaded, Ed25519PrivateKey):
            raise RuntimeError("TICKET_PRIVATE_KEY_PATH must contain an Ed25519 private key.")
        priv = loaded
    elif cfg.is_production:
        raise RuntimeError("TICKET_PRIVATE_KEY_PATH is required in production.")
    return MatchTicketService(private_key=priv, ttl_seconds=cfg.ticket_ttl_seconds)


def create_app(settings: Settings | None = None, init_infra: bool = True) -> FastAPI:
    cfg = settings or get_settings()
    cfg.validate_production_secrets()
    configure_logging(cfg.log_level)

    @asynccontextmanager
    async def lifespan(app_instance: FastAPI) -> AsyncIterator[None]:
        if init_infra and getattr(app_instance.state, "engine", None) is None:
            import redis.asyncio as aioredis

            engine, maker = create_engine_and_sessionmaker(cfg)
            app_instance.state.engine = engine
            app_instance.state.session_maker = maker
            redis_client = aioredis.Redis(host=cfg.redis_host, port=cfg.redis_port)
            app_instance.state.redis = redis_client
            app_instance.state.rate_limiter = RateLimiter(redis_client)
        yield
        if getattr(app_instance.state, "redis", None) is not None:
            await app_instance.state.redis.aclose()
        if getattr(app_instance.state, "engine", None) is not None:
            await app_instance.state.engine.dispose()

    docs_url = None if cfg.is_production else "/docs"
    redoc_url = None if cfg.is_production else "/redoc"
    openapi_url = None if cfg.is_production else "/openapi.json"

    app = FastAPI(
        title="Light Wars AR Backend API",
        version=cfg.app_version,
        docs_url=docs_url,
        redoc_url=redoc_url,
        openapi_url=openapi_url,
        lifespan=lifespan,
    )
    app.state.settings = cfg
    app.state.started_at = time.monotonic()
    app.state.clock = Clock()
    app.state.check_postgres = health.check_postgres
    app.state.check_redis = health.check_redis
    app.state.access_tokens = AccessTokenService(
        cfg.parsed_jwt_keys(),
        cfg.jwt_active_kid,
        cfg.jwt_issuer,
        cfg.jwt_audience,
        cfg.access_ttl_seconds,
    )
    app.state.ticket_service = _load_ticket_service(cfg)
    app.state.match_directory = StaticDirectory(cfg.match_server_public_addrs)
    app.state.rate_limiter = RateLimiter(None)

    verifiers: dict[str, Any] = {
        "apple": AppleIdentityVerifier(),
        "google_play_games": GooglePlayGamesIdentityVerifier(),
    }
    if not cfg.is_production:
        verifiers["fake"] = FakeIdentityVerifier()
    app.state.identity_verifiers = verifiers

    app.add_exception_handler(ApiError, cast(Any, api_error_handler))
    app.add_exception_handler(RequestValidationError, cast(Any, validation_error_handler))

    logger = logging.getLogger("lightwars.api")

    @app.middleware("http")
    async def request_middleware(
        request: Request,
        call_next: Callable[[Request], Awaitable[Response]],
    ) -> Response:
        req_id = request.headers.get("X-Request-ID") or str(uuid.uuid4())
        request.state.request_id = req_id
        tok_r = request_id_ctx.set(req_id)
        tok_u = user_id_ctx.set("")
        t0 = time.perf_counter()

        try:
            cl = request.headers.get("Content-Length")
            if cl and int(cl) > cfg.max_body_bytes:
                return problem_response(
                    request,
                    413,
                    ErrorCode.PAYLOAD_TOO_LARGE,
                    "Payload Too Large",
                    "Request body exceeds 16 KB.",
                )

            response = await call_next(request)
            response.headers["X-Request-ID"] = req_id
            route = request.scope.get("route")
            route_tpl = getattr(route, "path", request.url.path)
            latency_ms = round((time.perf_counter() - t0) * 1000.0, 2)
            metrics.record_http_request(request.method, route_tpl, response.status_code, latency_ms)
            logger.info(
                f"{request.method} {route_tpl} -> {response.status_code}",
                extra={
                    "request_id": req_id,
                    "route_template": route_tpl,
                    "status": response.status_code,
                    "latency_ms": latency_ms,
                },
            )
            return response
        finally:
            request_id_ctx.reset(tok_r)
            user_id_ctx.reset(tok_u)

    app.include_router(health.router)
    app.include_router(config_routes.router)
    app.include_router(auth.router)
    app.include_router(me.router)
    app.include_router(weapons.router)
    app.include_router(rooms.router)
    app.include_router(matches.router)
    app.include_router(leaderboards.router)
    app.include_router(iap.router)
    app.include_router(metrics.router)
    return app


app = create_app(init_infra=True)
