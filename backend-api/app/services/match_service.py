import hashlib
import hmac
import uuid
from datetime import datetime
from typing import Any, Dict, List

from app.config import Settings
from app.domain.scoring import compute_pvp_xp, compute_solo_xp
from app.errors import ApiError, ErrorCode
from app.repositories.match_repo import MatchRepository
from app.repositories.room_repo import RedisRoomRepository


class MatchService:
    def __init__(self, repo: MatchRepository, room_repo: RedisRoomRepository | None, settings: Settings) -> None:
        self._repo = repo
        self._rooms = room_repo
        self._settings = settings

    @staticmethod
    def verify_hmac_signature(
        service_keys: Dict[str, str],
        service_id: str | None,
        timestamp_str: str | None,
        signature: str | None,
        raw_body: bytes,
        now_ts: int,
        max_skew_s: int = 60,
    ) -> None:
        if not service_id or not timestamp_str or not signature:
            raise ApiError(401, ErrorCode.UNAUTHORIZED, "Missing HMAC Headers", "Internal auth headers required.")
        secret = service_keys.get(service_id)
        if not secret:
            raise ApiError(401, ErrorCode.UNAUTHORIZED, "Unknown Service", "Invalid X-Service-Id.")
        try:
            ts = int(timestamp_str)
        except ValueError as exc:
            raise ApiError(401, ErrorCode.UNAUTHORIZED, "Invalid Timestamp", "Bad X-Timestamp.") from exc

        if abs(now_ts - ts) > max_skew_s:
            raise ApiError(401, ErrorCode.UNAUTHORIZED, "Stale Timestamp", "HMAC timestamp outside allowed skew.")

        msg = timestamp_str.encode("utf-8") + b"." + raw_body
        expected = hmac.new(secret.encode("utf-8"), msg, hashlib.sha256).hexdigest()
        if not hmac.compare_digest(expected, signature):
            raise ApiError(401, ErrorCode.UNAUTHORIZED, "Bad Signature", "HMAC signature verification failed.")

    async def record_solo_complete(
        self, user_id: uuid.UUID, wave_reached: int, kills: int, shots_fired: int,
        shots_hit: int, duration_s: int, now: datetime
    ) -> Dict[str, Any]:
        try:
            xp = compute_solo_xp(wave_reached, kills, shots_fired, shots_hit, duration_s, self._settings.solo_match_xp_cap)
        except ValueError as exc:
            raise ApiError(422, ErrorCode.VALIDATION_ERROR, "Implausible Solo Result", str(exc)) from exc

        match_id = uuid.uuid4()
        await self._repo.create_match_with_roster(match_id, "solo", None, now, [(user_id, "none")])
        stats = await self._repo.get_match_stats(match_id)
        if stats:
            stats[0].kills = kills
            stats[0].shots_fired = shots_fired
            stats[0].shots_hit = shots_hit
            stats[0].xp_awarded = xp
        await self._repo.add_user_xp(user_id, xp)
        return {"match_id": str(match_id), "xp_awarded": xp}

    async def record_internal_match_result(
        self, match_id: uuid.UUID, started_at: datetime, ended_at: datetime,
        winner_team: str | None, players: List[Dict[str, Any]]
    ) -> Dict[str, Any]:
        match = await self._repo.get_match_for_update(match_id)
        if match is None:
            raise ApiError(404, ErrorCode.NOT_FOUND, "Match Not Found", "Unknown match_id.")

        existing_stats = await self._repo.get_match_stats(match_id)
        # Idempotent replay check
        if match.ended_at is not None:
            return {
                "match_id": str(match_id),
                "idempotent_replay": True,
                "grants": {str(s.user_id): s.xp_awarded for s in existing_stats},
            }

        roster_map = {str(s.user_id): s for s in existing_stats}
        duration_s = max(0, int((ended_at - started_at).total_seconds()))
        grants: Dict[str, int] = {}

        for p in players:
            uid = str(p["user_id"])
            if uid not in roster_map:
                raise ApiError(422, ErrorCode.VALIDATION_ERROR, "Unknown Roster Player", f"Player {uid} not in match roster.")
            if p["shots_hit"] > p["shots_fired"]:
                raise ApiError(422, ErrorCode.VALIDATION_ERROR, "Invalid Stats", "shots_hit > shots_fired.")

            stat = roster_map[uid]
            won = winner_team is not None and p["team_id"] == winner_team
            xp = compute_pvp_xp(
                p["kills"], won, p["shots_fired"], p["shots_hit"], duration_s, p["flagged"],
                self._settings.pvp_match_xp_cap, self._settings.pvp_min_duration_s,
            )
            stat.kills = p["kills"]
            stat.deaths = p["deaths"]
            stat.shots_fired = p["shots_fired"]
            stat.shots_hit = p["shots_hit"]
            stat.flagged = p["flagged"]
            stat.xp_awarded = xp
            grants[uid] = xp
            await self._repo.add_user_xp(uuid.UUID(uid), xp)

        match.winner_team = winner_team
        match.ended_at = ended_at

        if self._rooms is not None and match.room_code:
            await self._rooms.close_room(match.room_code)

        return {"match_id": str(match_id), "idempotent_replay": False, "grants": grants}
