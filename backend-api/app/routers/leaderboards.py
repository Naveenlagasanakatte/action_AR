from typing import Annotated, Any

from fastapi import APIRouter, Depends, Query, Request
from sqlalchemy.ext.asyncio import AsyncSession

from app.db.models import User
from app.deps import Clock, get_clock, get_current_user, get_db_session
from app.services.leaderboard_service import LeaderboardService

router = APIRouter(prefix="/v1/leaderboards", tags=["Leaderboards"])


def _get_redis(request: Request) -> Any:
    return getattr(request.app.state, "redis", None)


@router.get("/global", summary="Get global leaderboard")
async def get_global(
    request: Request,
    db: Annotated[AsyncSession, Depends(get_db_session)],
    clock: Annotated[Clock, Depends(get_clock)],
    limit: Annotated[int, Query(ge=1, le=100)] = 20,
    offset: Annotated[int, Query(ge=0)] = 0,
) -> dict[str, Any]:
    svc = LeaderboardService(db, _get_redis(request))
    return await svc.get_board("global", clock.now(), limit=limit, offset=offset)


@router.get("/daily", summary="Get UTC daily leaderboard")
async def get_daily(
    request: Request,
    db: Annotated[AsyncSession, Depends(get_db_session)],
    clock: Annotated[Clock, Depends(get_clock)],
    limit: Annotated[int, Query(ge=1, le=100)] = 20,
    offset: Annotated[int, Query(ge=0)] = 0,
) -> dict[str, Any]:
    svc = LeaderboardService(db, _get_redis(request))
    return await svc.get_board("daily", clock.now(), limit=limit, offset=offset)


@router.get("/weekly", summary="Get UTC ISO-week leaderboard")
async def get_weekly(
    request: Request,
    db: Annotated[AsyncSession, Depends(get_db_session)],
    clock: Annotated[Clock, Depends(get_clock)],
    limit: Annotated[int, Query(ge=1, le=100)] = 20,
    offset: Annotated[int, Query(ge=0)] = 0,
) -> dict[str, Any]:
    svc = LeaderboardService(db, _get_redis(request))
    return await svc.get_board("weekly", clock.now(), limit=limit, offset=offset)


@router.get("/me", summary="Get current player's ranks across leaderboards")
async def get_my_ranks(
    request: Request,
    user: Annotated[User, Depends(get_current_user)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    svc = LeaderboardService(db, _get_redis(request))
    return await svc.get_player_ranks(user.id, clock.now())
