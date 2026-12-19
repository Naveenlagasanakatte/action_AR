import logging
import time
import uuid

from fastapi import FastAPI, Request, Response

from app.config import Settings, get_settings
from app.logging_config import configure_logging
from app.routers import health


def create_app(settings: Settings | None = None) -> FastAPI:
    cfg = settings or get_settings()
    configure_logging(cfg.log_level)

    app = FastAPI(title="Light Wars AR Backend API", version=cfg.app_version)
    app.state.settings = cfg
    app.state.started_at = time.monotonic()
    app.state.check_postgres = health.check_postgres
    app.state.check_redis = health.check_redis

    # CORS is intentionally disabled by default in Phase 1.

    logger = logging.getLogger("lightwars.api")

    @app.middleware("http")
    async def request_id_middleware(request: Request, call_next) -> Response:
        req_id = request.headers.get("X-Request-ID") or str(uuid.uuid4())
        response = await call_next(request)
        response.headers["X-Request-ID"] = req_id
        logger.info(
            f"{request.method} {request.url.path} -> {response.status_code}",
            extra={"request_id": req_id},
        )
        return response

    app.include_router(health.router)
    return app


app = create_app()
