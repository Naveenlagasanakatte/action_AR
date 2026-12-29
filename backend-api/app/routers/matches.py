import uuid
from datetime import datetime
from typing import Annotated, Any

from fastapi import APIRouter, Depends, Request
from pydantic import BaseModel, ConfigDict, Field

from app.deps import (
    Clock,
    get_client_ip,
    get_clock,
    get_current_user,
    get_match_service,
    get_settings_dep,
)
from app.errors import ApiError, ErrorCode
from app.services.match_service import MatchService

router = APIRouter(tags=["Matches"])


class SoloCompleteRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    wave_reached: int = Field(ge=1, le=200)
    kills: int = Field(ge=0, le=5000)
    shots_fired: int = Field(ge=0, le=50000)
    shots_hit: int = Field(ge=0, le=50000)
    duration_s: int = Field(ge=5, le=7200)


class InternalPlayerStat(BaseModel):
    model_config = ConfigDict(extra="forbid")
    user_id: uuid.UUID
    team_id: str = Field(min_length=1, max_length=16)
    kills: int = Field(ge=0)
    deaths: int = Field(ge=0)
    shots_fired: int = Field(ge=0)
    shots_hit: int = Field(ge=0)
    flagged: bool = False


class InternalMatchResultRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    started_at: datetime
    ended_at: datetime
    winner_team: str | None = Field(default=None, max_length=16)
    players: list[InternalPlayerStat] = Field(min_length=1, max_length=12)


@router.post(
    "/v1/matches/solo/complete",
    summary="Submit unverified Solo match summary for capped XP",
)
async def complete_solo(
    body: SoloCompleteRequest,
    user: Annotated[Any, Depends(get_current_user)],
    svc: Annotated[MatchService, Depends(get_match_service)],
    clock: Annotated[Clock, Depends(get_clock)],
) -> dict[str, Any]:
    return await svc.record_solo_complete(
        user.id,
        body.wave_reached,
        body.kills,
        body.shots_fired,
        body.shots_hit,
        body.duration_s,
        clock.now(),
    )


@router.post(
    "/internal/matches/{match_id}/result",
    summary="HMAC-signed authoritative match result from Go match server",
)
async def post_internal_match_result(
    match_id: uuid.UUID,
    request: Request,
    svc: Annotated[MatchService, Depends(get_match_service)],
    clock: Annotated[Clock, Depends(get_clock)],
    settings: Annotated[Any, Depends(get_settings_dep)],
) -> dict[str, Any]:
    if settings.internal_allowed_ips:
        allowed = {ip.strip() for ip in settings.internal_allowed_ips.split(",") if ip.strip()}
        if get_client_ip(request) not in allowed:
            raise ApiError(
                403,
                ErrorCode.FORBIDDEN,
                "Forbidden",
                "IP not allowed for internal endpoint.",
            )

    raw_body = await request.body()
    MatchService.verify_hmac_signature(
        settings.parsed_service_keys(),
        request.headers.get("X-Service-Id"),
        request.headers.get("X-Timestamp"),
        request.headers.get("X-Signature"),
        raw_body,
        int(clock.now().timestamp()),
    )
    payload = InternalMatchResultRequest.model_validate_json(raw_body)
    return await svc.record_internal_match_result(
        match_id,
        payload.started_at,
        payload.ended_at,
        payload.winner_team,
        [p.model_dump() for p in payload.players],
    )
