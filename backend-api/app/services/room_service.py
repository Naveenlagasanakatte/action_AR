import hashlib
import io
import uuid
from datetime import datetime, timedelta
from typing import Any, Protocol

from app.config import Settings
from app.domain.codes import generate_room_code, normalize_room_code
from app.domain.tokens import MatchTicketService
from app.errors import ApiError, ErrorCode
from app.repositories.match_repo import MatchRepository
from app.repositories.room_repo import RedisRoomRepository


class IMatchServerDirectory(Protocol):
    def select_server(self, match_id: str) -> dict[str, Any]: ...


class StaticDirectory:
    """Consistently hashes match_id across MATCH_SERVER_PUBLIC_ADDRS."""

    def __init__(self, addrs_csv: str) -> None:
        self._servers: list[dict[str, Any]] = []
        for item in addrs_csv.split(","):
            parts = [p.strip() for p in item.split(":")]
            if len(parts) >= 2:
                self._servers.append({
                    "host": parts[0],
                    "port": int(parts[1]),
                    "region": parts[2] if len(parts) > 2 else "default",
                })
        if not self._servers:
            self._servers.append({"host": "127.0.0.1", "port": 7777, "region": "local"})

    def select_server(self, match_id: str) -> dict[str, Any]:
        digest = int.from_bytes(hashlib.sha256(match_id.encode("utf-8")).digest()[:4], "big")
        return self._servers[digest % len(self._servers)]


class AgonesDirectory:
    """Phase 12 stub for Agones GameServerAllocation."""

    def select_server(self, match_id: str) -> dict[str, Any]:
        raise ApiError(
            501,
            ErrorCode.NOT_CONFIGURED,
            "Agones Not Configured",
            "Agones allocation arrives in Phase 12.",
        )


class RoomService:
    def __init__(
        self,
        repo: RedisRoomRepository,
        match_repo: MatchRepository,
        directory: IMatchServerDirectory,
        tickets: MatchTicketService,
        settings: Settings,
    ) -> None:
        self._repo = repo
        self._match_repo = match_repo
        self._directory = directory
        self._tickets = tickets
        self._settings = settings

    async def create_room(
        self,
        user_id: str,
        display_name: str,
        mode: str,
        network_mode: str,
        capacity: int,
        now: datetime,
    ) -> dict[str, Any]:
        if network_mode == "lan":
            raise ApiError(
                501,
                ErrorCode.NOT_IMPLEMENTED,
                "LAN Reserved",
                "LAN rooms are reserved until Phase 9.",
            )
        if mode == "ffa" and not (2 <= capacity <= 4):
            raise ApiError(
                422,
                ErrorCode.VALIDATION_ERROR,
                "Invalid Capacity",
                "FFA capacity must be 2-4.",
            )
        if mode == "teams" and not (2 <= capacity <= 6):
            raise ApiError(
                422,
                ErrorCode.VALIDATION_ERROR,
                "Invalid Capacity",
                "Teams capacity must be 2-6.",
            )

        match_server = self._directory.select_server(str(uuid.uuid4()))
        for _ in range(8):
            code = generate_room_code()
            status, extra = await self._repo.create_room(
                code,
                user_id,
                display_name,
                mode,
                capacity,
                match_server,
                self._settings.room_ttl_seconds,
            )
            if status == "ALREADY_IN_ROOM":
                raise ApiError(
                    409,
                    ErrorCode.ALREADY_IN_ROOM,
                    "Already In Room",
                    f"Already in room {extra}.",
                    extra={"current_code": extra},
                )
            if status == "OK":
                room = await self._repo.get_room(code)
                assert room is not None
                return self._format_member_room(room, now)

        raise ApiError(
            503,
            ErrorCode.CODE_SPACE_EXHAUSTED,
            "Code Space Exhausted",
            "Could not allocate a unique room code.",
        )

    async def join_room(
        self,
        raw_code: str,
        user_id: str,
        display_name: str,
        now: datetime,
    ) -> dict[str, Any]:
        code = self._normalize_or_404(raw_code)
        status, extra = await self._repo.join_room(
            code,
            user_id,
            display_name,
            self._settings.room_ttl_seconds,
        )
        if status == "NOT_FOUND":
            raise ApiError(
                404,
                ErrorCode.ROOM_NOT_FOUND,
                "Room Not Found",
                "Room does not exist or has expired.",
            )
        if status == "ALREADY_IN_ROOM":
            raise ApiError(
                409,
                ErrorCode.ALREADY_IN_ROOM,
                "Already In Room",
                f"Already in room {extra}.",
                extra={"current_code": extra},
            )
        if status == "FULL":
            raise ApiError(409, ErrorCode.ROOM_FULL, "Room Full", "Room is at capacity.")
        if status == "NOT_JOINABLE":
            raise ApiError(
                409,
                ErrorCode.ROOM_NOT_JOINABLE,
                "Room Not Joinable",
                "Match has already started.",
            )

        room = await self._repo.get_room(code)
        assert room is not None
        return self._format_member_room(room, now)

    async def get_room_view(self, raw_code: str, user_id: str, now: datetime) -> dict[str, Any]:
        code = self._normalize_or_404(raw_code)
        room = await self._repo.get_room(code)
        if room is None:
            raise ApiError(
                404,
                ErrorCode.ROOM_NOT_FOUND,
                "Room Not Found",
                "Room does not exist or has expired.",
            )

        if user_id in room["players"]:
            return self._format_member_room(room, now)

        host_info = room["players"].get(room["host_id"], {})
        return {
            "code": room["code"],
            "mode": room["mode"],
            "state": room["state"],
            "player_count": len(room["players"]),
            "capacity": room["capacity"],
            "host_display_name": host_info.get("display_name", "Host"),
        }

    async def leave_room(self, raw_code: str, user_id: str) -> dict[str, Any]:
        code = self._normalize_or_404(raw_code)
        status = await self._repo.leave_room(code, user_id, self._settings.room_ttl_seconds)
        if status == "NOT_FOUND":
            raise ApiError(404, ErrorCode.ROOM_NOT_FOUND, "Room Not Found", "Room does not exist.")
        return {"left": True, "room_closed": status == "CLOSED"}

    async def set_ready(self, raw_code: str, user_id: str, ready: bool) -> dict[str, Any]:
        code = self._normalize_or_404(raw_code)
        status = await self._repo.set_ready(code, user_id, ready, self._settings.room_ttl_seconds)
        if status == "NOT_FOUND":
            raise ApiError(404, ErrorCode.ROOM_NOT_FOUND, "Room Not Found", "Room does not exist.")
        if status == "NOT_MEMBER":
            raise ApiError(403, ErrorCode.FORBIDDEN, "Not Member", "You are not in this room.")
        return {"ready": ready}

    async def start_room(self, raw_code: str, user_id: str, now: datetime) -> dict[str, Any]:
        code = self._normalize_or_404(raw_code)
        match_id = str(uuid.uuid4())
        status = await self._repo.start_room(code, user_id, match_id, 1800)
        if status == "NOT_FOUND":
            raise ApiError(404, ErrorCode.ROOM_NOT_FOUND, "Room Not Found", "Room does not exist.")
        if status == "FORBIDDEN":
            raise ApiError(
                403,
                ErrorCode.FORBIDDEN,
                "Host Only",
                "Only the host can start the match.",
            )
        if status in ("TOO_FEW", "NOT_READY", "TEAMS_UNBALANCED", "NOT_JOINABLE"):
            raise ApiError(
                409,
                ErrorCode.ROOM_NOT_JOINABLE,
                "Cannot Start",
                f"Cannot start match ({status}).",
            )

        room = await self._repo.get_room(code)
        assert room is not None
        roster = [(uuid.UUID(uid), p["team"]) for uid, p in room["players"].items()]
        await self._match_repo.create_match_with_roster(
            uuid.UUID(match_id),
            room["mode"],
            code,
            now,
            roster,
        )

        player_count = len(room["players"])
        tickets = {
            uid: self._tickets.issue(
                uid, match_id, code, p["team"], p["display_name"], now,
                mode=room["mode"], cap=room["capacity"], players=player_count, lo=["pistol"],
            )
            for uid, p in room["players"].items()
        }
        return {"match_id": match_id, "match_server": room["match_server"], "tickets": tickets}

    async def get_ticket(self, raw_code: str, user_id: str, now: datetime) -> dict[str, Any]:
        code = self._normalize_or_404(raw_code)
        room = await self._repo.get_room(code)
        if room is None:
            raise ApiError(404, ErrorCode.ROOM_NOT_FOUND, "Room Not Found", "Room does not exist.")
        if user_id not in room["players"]:
            raise ApiError(403, ErrorCode.FORBIDDEN, "Not Member", "Not a room member.")
        if room["state"] not in ("starting", "in_match") or not room["match_id"]:
            raise ApiError(
                409,
                ErrorCode.ROOM_NOT_JOINABLE,
                "Match Not Started",
                "Match has not started.",
            )
        p = room["players"][user_id]
        token = self._tickets.issue(
            user_id, room["match_id"], code, p["team"], p["display_name"], now,
            mode=room["mode"], cap=room["capacity"], players=len(room["players"]), lo=["pistol"],
        )
        return {"ticket": token, "match_id": room["match_id"], "match_server": room["match_server"]}

    async def get_qr(self, raw_code: str, fmt: str) -> tuple[str, str]:
        code = self._normalize_or_404(raw_code)
        room = await self._repo.get_room(code)
        if room is None:
            raise ApiError(404, ErrorCode.ROOM_NOT_FOUND, "Room Not Found", "Room does not exist.")
        payload = f"lightwars://join?c={code}"
        if fmt == "svg":
            import segno

            qr = segno.make(payload)
            buf = io.BytesIO()
            qr.save(buf, kind="svg", xmldecl=False)
            return "image/svg+xml", buf.getvalue().decode("utf-8")
        return "application/json", payload

    def _normalize_or_404(self, raw_code: str) -> str:
        try:
            return normalize_room_code(raw_code)
        except ValueError as exc:
            raise ApiError(
                404,
                ErrorCode.ROOM_NOT_FOUND,
                "Room Not Found",
                "Invalid or unknown room code.",
            ) from exc

    @staticmethod
    def _format_member_room(room: dict[str, Any], now: datetime) -> dict[str, Any]:
        return {
            "code": room["code"],
            "mode": room["mode"],
            "state": room["state"],
            "capacity": room["capacity"],
            "host_id": room["host_id"],
            "players": [
                {
                    "user_id": uid,
                    "display_name": p["display_name"],
                    "team": p["team"],
                    "ready": p["ready"],
                }
                for uid, p in room["players"].items()
            ],
            "match_server": room["match_server"],
            "expires_at": (now + timedelta(seconds=room.get("ttl_remaining", 1800))).isoformat(),
        }
