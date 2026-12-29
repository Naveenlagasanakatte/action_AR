import hashlib
import hmac
import json
import uuid
from datetime import UTC, datetime, timedelta
from typing import Any
from unittest.mock import patch

import pytest

from app.config import Settings
from app.db.models import (
    AuthIdentity,
    LeaderboardScore,
    Match,
    MatchStat,
    PlayerEntitlement,
    PlayerInventory,
    PlayerReward,
    RefreshToken,
    User,
    UserLoadout,
    WeaponCatalog,
)
from app.domain.economy import list_all_skins, list_all_tacticals
from app.domain.tokens import AccessTokenService, MatchTicketService
from app.errors import ApiError
from app.repositories.auth_repo import AuthRepository
from app.repositories.match_repo import MatchRepository
from app.repositories.room_repo import RedisRoomRepository
from app.services.auth_service import (
    AppleIdentityVerifier,
    AuthService,
    FakeIdentityVerifier,
    GooglePlayGamesIdentityVerifier,
)
from app.services.economy_service import EconomyService
from app.services.iap_service import (
    AppleStoreVerifier,
    GooglePlayVerifier,
    IapService,
    SandboxReceiptVerifier,
)
from app.services.leaderboard_service import LeaderboardService
from app.services.match_service import MatchService
from app.services.rate_limiter import RateLimiter
from app.services.room_service import AgonesDirectory, RoomService, StaticDirectory

NOW = datetime(2026, 6, 1, 12, 0, 0, tzinfo=UTC)


class FakeResult:
    def __init__(self, rows: list[Any] | None = None, rowcount: int = 0) -> None:
        self._rows = list(rows or [])
        self.rowcount = rowcount

    def all(self) -> list[Any]:
        return list(self._rows)

    def one(self) -> Any:
        return self._rows[0]

    def scalar_one_or_none(self) -> Any:
        return self._rows[0] if self._rows else None

    def scalars(self) -> "FakeResult":
        return self


class FakeAsyncSession:
    def __init__(
        self,
        responses: list[Any] | None = None,
        gets: dict[tuple[type[Any], Any], Any] | None = None,
    ) -> None:
        self._responses = list(responses or [])
        self._gets = dict(gets or {})
        self.added: list[Any] = []
        self.flushed = 0

    async def execute(self, stmt: Any) -> FakeResult:
        if not self._responses:
            return FakeResult([])
        item = self._responses.pop(0)
        if isinstance(item, FakeResult):
            return item
        if isinstance(item, list):
            return FakeResult(item)
        return FakeResult([item] if item is not None else [])

    async def get(self, model: type[Any], key: Any) -> Any:
        return self._gets.get((model, key))

    def add(self, obj: Any) -> None:
        self.added.append(obj)

    async def flush(self) -> None:
        self.flushed += 1


class FakeScript:
    def __init__(self, handler: Any) -> None:
        self._handler = handler

    async def __call__(self, keys: list[str], args: list[str]) -> Any:
        return await self._handler(keys, args)


class FakeRedis:
    def __init__(
        self,
        *,
        script_results: list[Any] | None = None,
        raise_on_script: Exception | None = None,
        raise_on_lb: Exception | None = None,
    ) -> None:
        self.script_results = list(script_results or [])
        self.raise_on_script = raise_on_script
        self.raise_on_lb = raise_on_lb
        self.kv: dict[str, Any] = {}
        self.hashes: dict[str, dict[bytes, bytes]] = {}
        self.zsets: dict[str, dict[str, float]] = {}
        self.ttls: dict[str, int] = {}

    def register_script(self, _src: str) -> FakeScript:
        async def _run(keys: list[str], args: list[str]) -> Any:
            if self.raise_on_script is not None:
                raise self.raise_on_script
            return self.script_results.pop(0) if self.script_results else [b"OK"]

        return FakeScript(_run)

    async def set(self, key: str, value: str, ex: int = 0, nx: bool = False) -> bool:
        if self.raise_on_lb is not None:
            raise self.raise_on_lb
        if nx and key in self.kv:
            return False
        self.kv[key] = value
        return True

    async def zincrby(self, key: str, amount: float, member: str) -> float:
        if self.raise_on_lb is not None:
            raise self.raise_on_lb
        z = self.zsets.setdefault(key, {})
        z[member] = z.get(member, 0.0) + amount
        return z[member]

    async def expire(self, key: str, ttl: int) -> bool:
        self.ttls[key] = ttl
        return True

    async def zrevrange(
        self,
        key: str,
        start: int,
        end: int,
        withscores: bool = False,
    ) -> list[Any]:
        if self.raise_on_lb is not None:
            raise self.raise_on_lb
        z = self.zsets.get(key, {})
        ordered = sorted(z.items(), key=lambda kv: kv[1], reverse=True)[start : end + 1]
        if withscores:
            return [(m.encode(), s) for m, s in ordered]
        return [m.encode() for m, _ in ordered]

    async def zrevrank(self, key: str, member: str) -> int | None:
        if self.raise_on_lb is not None:
            raise self.raise_on_lb
        z = self.zsets.get(key, {})
        if member not in z:
            return None
        ordered = [m for m, _ in sorted(z.items(), key=lambda kv: kv[1], reverse=True)]
        return ordered.index(member)

    async def zscore(self, key: str, member: str) -> float | None:
        if self.raise_on_lb is not None:
            raise self.raise_on_lb
        return self.zsets.get(key, {}).get(member)

    async def delete(self, key: str) -> int:
        self.zsets.pop(key, None)
        return 1

    async def zadd(self, key: str, mapping: dict[str, float]) -> int:
        self.zsets.setdefault(key, {}).update(mapping)
        return len(mapping)

    async def hgetall(self, key: str) -> dict[bytes, bytes]:
        return dict(self.hashes.get(key, {}))

    async def ttl(self, key: str) -> int:
        return self.ttls.get(key, -1)


def _settings(**overrides: Any) -> Settings:
    data: dict[str, Any] = {
        "app_env": "test",
        "jwt_secret_keys": "test-secret-012345678901234567890123",
        "jwt_active_kid": "k1",
        "service_keys": "match-server-1:svc-secret-0123456789",
        "room_ttl_seconds": 600,
        "room_max_ttl_seconds": 1800,
        "pvp_match_xp_cap": 500,
        "pvp_min_duration_s": 30,
        "solo_match_xp_cap": 300,
    }
    data.update(overrides)
    return Settings(**data)


def _user(xp: int = 0, coins: int = 0) -> User:
    return User(
        id=uuid.uuid4(),
        display_name="Tester",
        auth_provider="guest",
        xp=xp,
        coins=coins,
        active_loadout_slot=1,
        created_at=NOW,
        updated_at=NOW,
    )


def _weapon(
    wid: str = "pistol",
    unlock_level: int = 1,
    unlock_cost_coins: int = 0,
    is_available: bool = True,
) -> WeaponCatalog:
    return WeaponCatalog(
        weapon_id=wid,
        display_name=wid.title(),
        damage=20,
        fire_rate_ms=300,
        mag_size=12,
        reload_ms=1200,
        unlock_level=unlock_level,
        unlock_cost_coins=unlock_cost_coins,
        is_available=is_available,
    )


def test_economy_catalog_helpers() -> None:
    assert list_all_tacticals()
    assert list_all_skins()


@pytest.mark.asyncio
async def test_economy_service_inventory_and_unlock() -> None:
    u = _user(xp=0, coins=200)

    # get_inventory grants missing starters
    db = FakeAsyncSession(responses=[[], []])
    svc = EconomyService(db)  # type: ignore[arg-type]
    inv = await svc.get_inventory(u, NOW)
    assert len(db.added) == 3
    assert inv["weapons"] == []

    # unlock_weapon: not found
    db_nf = FakeAsyncSession(responses=[[], None])
    with pytest.raises(ApiError) as exc:
        await EconomyService(db_nf).unlock_weapon(u, "nope", NOW)  # type: ignore[arg-type]
    assert exc.value.status_code == 404

    # unlock_weapon: already owned
    db_owned = FakeAsyncSession(
        responses=[[("weapon", "smg")], _weapon("smg"), [("weapon", "smg")]]
    )
    res_owned = await EconomyService(db_owned).unlock_weapon(u, "smg", NOW)  # type: ignore[arg-type]
    assert res_owned["already_owned"] is True

    # unlock_weapon: unlocked by level
    db_lvl = FakeAsyncSession(responses=[[], _weapon("pistol", unlock_level=1), []])
    res_lvl = await EconomyService(db_lvl).unlock_weapon(u, "pistol", NOW)  # type: ignore[arg-type]
    assert res_lvl["source"] == "level"

    # unlock_weapon: unlocked by coins
    db_coin = FakeAsyncSession(
        responses=[[], _weapon("smg", unlock_level=5, unlock_cost_coins=150), []]
    )
    res_coin = await EconomyService(db_coin).unlock_weapon(u, "smg", NOW)  # type: ignore[arg-type]
    assert res_coin["source"] == "coins"
    assert u.coins == 50

    # unlock_weapon: requirements not met
    db_lock = FakeAsyncSession(
        responses=[[], _weapon("rocket", unlock_level=10, unlock_cost_coins=400), []]
    )
    with pytest.raises(ApiError) as exc2:
        await EconomyService(db_lock).unlock_weapon(u, "rocket", NOW)  # type: ignore[arg-type]
    assert exc2.value.status_code == 403


@pytest.mark.asyncio
async def test_economy_service_loadouts_rewards_and_level_ups() -> None:
    u = _user(xp=0, coins=0)
    full_owned = [("weapon", "pistol"), ("tactical", "emp_grenade"), ("skin", "default")]

    # invalid slot / tactical / skin / unknown weapon
    svc_err = EconomyService(FakeAsyncSession())  # type: ignore[arg-type]
    with pytest.raises(ApiError):
        await svc_err.validate_and_save_loadout(u, 4, "pistol", "emp_grenade", "default", NOW)
    with pytest.raises(ApiError):
        await svc_err.validate_and_save_loadout(u, 1, "pistol", "bad_tac", "default", NOW)
    with pytest.raises(ApiError):
        await svc_err.validate_and_save_loadout(u, 1, "pistol", "emp_grenade", "bad_skin", NOW)

    with pytest.raises(ApiError):
        await EconomyService(
            FakeAsyncSession(responses=[[], full_owned, None])  # type: ignore[arg-type]
        ).validate_and_save_loadout(u, 1, "ghost", "emp_grenade", "default", NOW)

    # locked weapon / tactical / skin
    with pytest.raises(ApiError):
        await EconomyService(
            FakeAsyncSession(
                responses=[[], [], _weapon("rocket", unlock_level=9)]  # type: ignore[arg-type]
            )
        ).validate_and_save_loadout(u, 1, "rocket", "emp_grenade", "default", NOW)
    with pytest.raises(ApiError):
        await EconomyService(
            FakeAsyncSession(
                responses=[[], [("weapon", "pistol")], _weapon("pistol")]  # type: ignore[arg-type]
            )
        ).validate_and_save_loadout(u, 1, "pistol", "rocket", "default", NOW)
    with pytest.raises(ApiError):
        await EconomyService(
            FakeAsyncSession(
                responses=[[], [("weapon", "pistol")], _weapon("pistol")]  # type: ignore[arg-type]
            )
        ).validate_and_save_loadout(u, 1, "pistol", "emp_grenade", "cobalt_grid", NOW)

    # insert new loadout & update existing loadout
    db_new = FakeAsyncSession(responses=[[], full_owned, _weapon("pistol"), None])
    saved = await EconomyService(db_new).validate_and_save_loadout(  # type: ignore[arg-type]
        u, 2, "pistol", "emp_grenade", "default", NOW
    )
    assert saved["slot"] == 2
    assert u.active_loadout_slot == 2

    existing_lo = UserLoadout(
        id=uuid.uuid4(),
        user_id=u.id,
        slot_index=2,
        weapon_id="pistol",
        tactical_item="emp_grenade",
        skin_id="default",
    )
    db_upd = FakeAsyncSession(responses=[[], full_owned, _weapon("pistol"), existing_lo])
    await EconomyService(db_upd).validate_and_save_loadout(  # type: ignore[arg-type]
        u, 2, "pistol", "emp_grenade", "default", NOW
    )

    # rewards: grant new, grant duplicate, list, claim missing, claim ok, claim already
    rw = PlayerReward(
        id=uuid.uuid4(),
        user_id=u.id,
        source_type="match",
        source_id="m1",
        reward_type="xp_coins",
        reward_payload_json=json.dumps({"xp": 50, "coins": 25}),
        status="pending",
        created_at=NOW,
    )
    assert (
        await EconomyService(
            FakeAsyncSession(responses=[None])  # type: ignore[arg-type]
        ).grant_idempotent_reward(u.id, "match", "m1", "xp_coins", {"xp": 10}, NOW)
        is not None
    )
    assert (
        await EconomyService(
            FakeAsyncSession(responses=[rw])  # type: ignore[arg-type]
        ).grant_idempotent_reward(u.id, "match", "m1", "xp_coins", {"xp": 10}, NOW)
        is None
    )
    listed = await EconomyService(
        FakeAsyncSession(responses=[[rw]])  # type: ignore[arg-type]
    ).list_rewards(u.id)
    assert listed[0]["status"] == "pending"

    with pytest.raises(ApiError):
        await EconomyService(
            FakeAsyncSession(responses=[None])  # type: ignore[arg-type]
        ).claim_reward(u, rw.id, NOW)

    claimed = await EconomyService(
        FakeAsyncSession(responses=[rw])  # type: ignore[arg-type]
    ).claim_reward(u, rw.id, NOW)
    assert claimed["already_claimed"] is False
    assert u.xp == 50 and u.coins == 25

    claimed2 = await EconomyService(
        FakeAsyncSession(responses=[rw])  # type: ignore[arg-type]
    ).claim_reward(u, rw.id, NOW)
    assert claimed2["already_claimed"] is True

    # process_level_ups: no level up and multi-level up
    assert (
        await EconomyService(FakeAsyncSession()).process_level_ups(u, 0, 10, NOW) == []  # type: ignore[arg-type]
    )
    db_lu = FakeAsyncSession(
        responses=[[], [], [_weapon("pistol", 1), _weapon("smg", 2)], None, None, None]
    )
    lvls = await EconomyService(db_lu).process_level_ups(u, 0, 1500, NOW)  # type: ignore[arg-type]
    assert lvls


@pytest.mark.asyncio
async def test_leaderboard_service_redis_and_fallback() -> None:
    u = _user()
    mid = uuid.uuid4()
    redis = FakeRedis()

    # points <= 0 ignored
    await LeaderboardService(FakeAsyncSession(), redis).record_match_score(mid, u.id, 0, NOW)  # type: ignore[arg-type]

    # record new PG row + Redis update + dedup on second call
    db1 = FakeAsyncSession(responses=[None])
    lb = LeaderboardService(db1, redis)  # type: ignore[arg-type]
    await lb.record_match_score(mid, u.id, 100, NOW)
    assert len(db1.added) == 1

    existing_lb = LeaderboardScore(
        user_id=u.id,
        global_score=100,
        matches_played=1,
        updated_at=NOW,
    )
    db2 = FakeAsyncSession(responses=[existing_lb])
    await LeaderboardService(db2, redis).record_match_score(mid, u.id, 50, NOW)  # type: ignore[arg-type]
    assert existing_lb.global_score == 150

    # no redis branch
    await LeaderboardService(
        FakeAsyncSession(responses=[None]),  # type: ignore[arg-type]
        None,
    ).record_match_score(mid, u.id, 20, NOW)

    # Redis failure does not raise
    await LeaderboardService(
        FakeAsyncSession(responses=[None]),  # type: ignore[arg-type]
        FakeRedis(raise_on_lb=RuntimeError("boom")),
    ).record_match_score(uuid.uuid4(), u.id, 20, NOW)

    # get_board with Redis (including invalid UUID member)
    await redis.zincrby("lb:global", 5, "not-a-uuid")
    board = await LeaderboardService(
        FakeAsyncSession(responses=[[u]]),  # type: ignore[arg-type]
        redis,
    ).get_board("global", NOW)
    assert board["source"] == "redis"
    assert board["entries"][0]["user_id"] == str(u.id)

    # daily & weekly + empty redis
    assert (
        await LeaderboardService(FakeAsyncSession(), FakeRedis()).get_board("daily", NOW)  # type: ignore[arg-type]
    )["entries"] == []
    assert (
        await LeaderboardService(FakeAsyncSession(), None).get_board(  # type: ignore[arg-type]
            "weekly", NOW
        )
    )["source"] == "postgres_fallback"

    # redis error fallback to postgres
    fb = await LeaderboardService(
        FakeAsyncSession(responses=[[(existing_lb, "Tester")]]),  # type: ignore[arg-type]
        FakeRedis(raise_on_lb=RuntimeError("down")),
    ).get_board("global", NOW)
    assert fb["source"] == "postgres_fallback"
    assert fb["entries"][0]["display_name"] == "Tester"

    # get_player_ranks Redis + fallback
    ranks = await LeaderboardService(FakeAsyncSession(), redis).get_player_ranks(u.id, NOW)  # type: ignore[arg-type]
    assert ranks["global"]["rank"] == 1

    ranks_fb = await LeaderboardService(
        FakeAsyncSession(responses=[existing_lb]),  # type: ignore[arg-type]
        FakeRedis(raise_on_lb=RuntimeError("down")),
    ).get_player_ranks(u.id, NOW)
    assert ranks_fb["global"]["score"] == 150

    # reconcile
    assert (
        await LeaderboardService(FakeAsyncSession(), None).reconcile_global_from_postgres() == 0  # type: ignore[arg-type]
    )
    assert (
        await LeaderboardService(
            FakeAsyncSession(responses=[[]]),  # type: ignore[arg-type]
            redis,
        ).reconcile_global_from_postgres()
        == 0
    )
    assert (
        await LeaderboardService(
            FakeAsyncSession(responses=[[existing_lb]]),  # type: ignore[arg-type]
            redis,
        ).reconcile_global_from_postgres()
        == 1
    )


@pytest.mark.asyncio
async def test_iap_service_verifiers_and_flows() -> None:
    u = _user()
    with pytest.raises(ApiError):
        await AppleStoreVerifier(False).verify("apple", "p", "t", "r")
    assert (await AppleStoreVerifier(True).verify("apple", "p", "t", "r")).valid is False
    with pytest.raises(ApiError):
        await GooglePlayVerifier(False).verify("google", "p", "t", "r")
    assert (await GooglePlayVerifier(True).verify("google", "p", "t", "r")).valid is False

    sandbox = SandboxReceiptVerifier()
    assert (await sandbox.verify("sandbox", "p", "t", "REJECT_x")).status == "rejected"
    assert (await sandbox.verify("sandbox", "p", "t", "REFUND_x")).status == "refunded"
    assert (await sandbox.verify("sandbox", "p", "t", "PENDING_x")).status == "pending"
    assert (await sandbox.verify("sandbox", "p", "t", "OK_x")).valid is True

    pid = "com.lightwars.skin.solar_flare"
    # unknown product
    with pytest.raises(ApiError):
        await IapService(FakeAsyncSession(), sandbox).verify_and_grant(  # type: ignore[arg-type]
            u, "sandbox", "unknown", "tx1", "OK", NOW
        )

    # new grant
    db_new = FakeAsyncSession(responses=[None, None, []])
    res = await IapService(db_new, sandbox).verify_and_grant(  # type: ignore[arg-type]
        u, "sandbox", pid, "tx1", "OK", NOW
    )
    assert res["status"] == "granted" and res["already_granted"] is False

    # reactivate existing entitlement & skip existing skin
    ent = PlayerEntitlement(
        id=uuid.uuid4(),
        user_id=u.id,
        product_id=pid,
        transaction_id=uuid.uuid4(),
        active=False,
        granted_at=NOW,
    )
    tx_pending = type(
        "Tx",
        (),
        {"id": uuid.uuid4(), "user_id": u.id, "status": "pending", "raw_status_reason": ""},
    )()
    db_re = FakeAsyncSession(responses=[tx_pending, ent, ["solar_flare"]])
    res_re = await IapService(db_re, sandbox).verify_and_grant(  # type: ignore[arg-type]
        u, "sandbox", pid, "tx2", "OK", NOW
    )
    assert res_re["status"] == "granted" and ent.active is True

    # duplicate granted tx (idempotent) & conflict with another user
    tx_done = type("Tx", (), {"id": uuid.uuid4(), "user_id": u.id, "status": "granted"})()
    res_dup = await IapService(
        FakeAsyncSession(responses=[tx_done]),  # type: ignore[arg-type]
        sandbox,
    ).verify_and_grant(u, "sandbox", pid, "tx1", "OK", NOW)
    assert res_dup["already_granted"] is True

    tx_other = type(
        "Tx", (), {"id": uuid.uuid4(), "user_id": uuid.uuid4(), "status": "granted"}
    )()
    with pytest.raises(ApiError):
        await IapService(
            FakeAsyncSession(responses=[tx_other]),  # type: ignore[arg-type]
            sandbox,
        ).verify_and_grant(u, "sandbox", pid, "tx1", "OK", NOW)

    # refunded revokes entitlement; rejected returns non-granted
    res_ref = await IapService(
        FakeAsyncSession(responses=[None, ent]),  # type: ignore[arg-type]
        sandbox,
    ).verify_and_grant(u, "sandbox", pid, "tx3", "REFUND_1", NOW)
    assert res_ref["status"] == "refunded" and ent.active is False

    res_rej = await IapService(
        FakeAsyncSession(responses=[None]),  # type: ignore[arg-type]
        sandbox,
    ).verify_and_grant(u, "sandbox", pid, "tx4", "REJECT_1", NOW)
    assert res_rej["status"] == "rejected"


@pytest.mark.asyncio
async def test_room_service_and_directories() -> None:
    d_default = StaticDirectory("")
    assert d_default.select_server("m1")["port"] == 7777
    d_multi = StaticDirectory("1.2.3.4:7000:us,5.6.7.8:7001")
    assert d_multi.select_server("m2")["host"] in ("1.2.3.4", "5.6.7.8")
    with pytest.raises(ApiError):
        AgonesDirectory().select_server("m1")

    u1, u2 = str(uuid.uuid4()), str(uuid.uuid4())
    room_data = {
        "code": "ABC234",
        "mode": "ffa",
        "state": "lobby",
        "host_id": u1,
        "capacity": 4,
        "created_at": 100.0,
        "match_server": {"host": "127.0.0.1", "port": 7777, "region": "local"},
        "match_id": "",
        "players": {
            u1: {"display_name": "P1", "team": "none", "ready": True},
            u2: {"display_name": "P2", "team": "none", "ready": True},
        },
        "ttl_remaining": 500,
    }

    class FakeRoomRepo:
        def __init__(self) -> None:
            self.room: dict[str, Any] | None = room_data
            self.create_res: list[tuple[str, str | None]] = [("OK", "ABC234")]
            self.join_res = ("OK", "none")
            self.leave_res = "OK"
            self.ready_res = "OK"
            self.start_res = "OK"

        async def create_room(self, *_a: Any) -> tuple[str, str | None]:
            return self.create_res.pop(0)

        async def join_room(self, *_a: Any) -> tuple[str, str | None]:
            return self.join_res

        async def leave_room(self, *_a: Any) -> str:
            return self.leave_res

        async def set_ready(self, *_a: Any) -> str:
            return self.ready_res

        async def start_room(self, *_a: Any) -> str:
            return self.start_res

        async def get_room(self, _code: str) -> dict[str, Any] | None:
            return self.room

    class FakeMatchRepo:
        async def create_match_with_roster(self, *_a: Any) -> None:
            return None

    repo = FakeRoomRepo()
    tickets = MatchTicketService()
    svc = RoomService(repo, FakeMatchRepo(), d_default, tickets, _settings())  # type: ignore[arg-type]

    # create validation errors + ok + already in room + exhausted
    with pytest.raises(ApiError):
        await svc.create_room(u1, "P1", "ffa", "lan", 4, NOW)
    with pytest.raises(ApiError):
        await svc.create_room(u1, "P1", "ffa", "cloud", 5, NOW)
    with pytest.raises(ApiError):
        await svc.create_room(u1, "P1", "teams", "cloud", 7, NOW)
    created = await svc.create_room(u1, "P1", "ffa", "cloud", 4, NOW)
    assert created["code"] == "ABC234"
    repo.create_res = [("ALREADY_IN_ROOM", "ABC234")]
    with pytest.raises(ApiError):
        await svc.create_room(u1, "P1", "ffa", "cloud", 4, NOW)
    repo.create_res = [("COLLISION", "X")] * 8
    with pytest.raises(ApiError):
        await svc.create_room(u1, "P1", "ffa", "cloud", 4, NOW)

    # join statuses
    assert (await svc.join_room("ABC234", u2, "P2", NOW))["code"] == "ABC234"
    for st in ("NOT_FOUND", "ALREADY_IN_ROOM", "FULL", "NOT_JOINABLE"):
        repo.join_res = (st, "XYZ234")
        with pytest.raises(ApiError):
            await svc.join_room("ABC234", u2, "P2", NOW)

    # get_room_view member, non-member, missing, invalid code
    assert "players" in await svc.get_room_view("ABC234", u1, NOW)
    preview = await svc.get_room_view("ABC234", str(uuid.uuid4()), NOW)
    assert "player_count" in preview
    with pytest.raises(ApiError):
        await svc.get_room_view("!!!", u1, NOW)

    # leave & ready
    assert await svc.leave_room("ABC234", u1) == {"left": True, "room_closed": False}
    repo.leave_res = "CLOSED"
    assert await svc.leave_room("ABC234", u1) == {"left": True, "room_closed": True}
    repo.leave_res = "NOT_FOUND"
    with pytest.raises(ApiError):
        await svc.leave_room("ABC234", u1)
    assert await svc.set_ready("ABC234", u1, True) == {"ready": True}
    for st in ("NOT_FOUND", "NOT_MEMBER"):
        repo.ready_res = st
        with pytest.raises(ApiError):
            await svc.set_ready("ABC234", u1, True)

    # start_room
    started = await svc.start_room("ABC234", u1, NOW)
    assert u1 in started["tickets"]
    for st in ("NOT_FOUND", "FORBIDDEN", "TOO_FEW", "NOT_READY", "TEAMS_UNBALANCED"):
        repo.start_res = st
        with pytest.raises(ApiError):
            await svc.start_room("ABC234", u1, NOW)

    # get_ticket
    with pytest.raises(ApiError):
        await svc.get_ticket("ABC234", str(uuid.uuid4()), NOW)
    with pytest.raises(ApiError):
        await svc.get_ticket("ABC234", u1, NOW)
    room_data["state"] = "in_match"
    room_data["match_id"] = str(uuid.uuid4())
    assert "ticket" in await svc.get_ticket("ABC234", u1, NOW)

    # qr json & svg
    assert (await svc.get_qr("ABC234", "json"))[0] == "application/json"
    mime_svg, svg = await svc.get_qr("ABC234", "svg")
    assert mime_svg == "image/svg+xml" and "<svg" in svg

    repo.room = None
    with pytest.raises(ApiError):
        await svc.get_room_view("ABC234", u1, NOW)
    with pytest.raises(ApiError):
        await svc.get_ticket("ABC234", u1, NOW)
    with pytest.raises(ApiError):
        await svc.get_qr("ABC234", "json")


@pytest.mark.asyncio
async def test_match_service_hmac_solo_and_internal() -> None:
    keys = {"svc1": "mysecret"}
    body = b'{"ok":true}'
    ts = str(int(NOW.timestamp()))
    sig = hmac.new(b"mysecret", ts.encode() + b"." + body, hashlib.sha256).hexdigest()
    MatchService.verify_hmac_signature(keys, "svc1", ts, sig, body, int(NOW.timestamp()))

    for sid, tsv, s in [
        (None, ts, sig),
        ("bad", ts, sig),
        ("svc1", "notanint", sig),
        ("svc1", str(int(NOW.timestamp()) - 120), sig),
        ("svc1", ts, "deadbeef"),
    ]:
        with pytest.raises(ApiError):
            MatchService.verify_hmac_signature(keys, sid, tsv, s, body, int(NOW.timestamp()))

    cfg = _settings()
    u = _user()
    mid = uuid.uuid4()
    ms = MatchStat(
        match_id=mid,
        user_id=u.id,
        team_id="red",
        kills=0,
        deaths=0,
        shots_fired=0,
        shots_hit=0,
        xp_awarded=0,
        flagged=False,
    )
    match = Match(id=mid, mode="teams", room_code="ABC234", started_at=NOW, ended_at=None)

    class FakeMatchRepo:
        def __init__(self, db: FakeAsyncSession) -> None:
            self._db = db
            self.m: Match | None = match
            self.stats = [ms]
            self.xp_added = 0

        async def create_match_with_roster(self, *_a: Any) -> Match:
            return match

        async def get_match_stats(self, _mid: uuid.UUID) -> list[MatchStat]:
            return self.stats

        async def add_user_xp(self, _uid: uuid.UUID, xp: int) -> None:
            self.xp_added += xp

        async def get_match_for_update(self, _mid: uuid.UUID) -> Match | None:
            return self.m

    class FakeRoomCloser:
        def __init__(self) -> None:
            self.closed: list[str] = []

        async def close_room(self, code: str) -> None:
            self.closed.append(code)

    # solo complete ok & implausible
    mr = FakeMatchRepo(FakeAsyncSession())
    svc = MatchService(mr, FakeRoomCloser(), cfg)  # type: ignore[arg-type]
    solo = await svc.record_solo_complete(u.id, 3, 10, 20, 10, 60, NOW)
    assert solo["xp_awarded"] > 0
    with pytest.raises(ApiError):
        await svc.record_solo_complete(u.id, 1, 5, 10, 99, 60, NOW)

    # internal match result validation errors
    p = {
        "user_id": u.id,
        "team_id": "red",
        "kills": 4,
        "deaths": 1,
        "shots_fired": 10,
        "shots_hit": 5,
        "flagged": False,
    }
    mr.m = None
    with pytest.raises(ApiError):
        await svc.record_internal_match_result(mid, NOW, NOW + timedelta(seconds=60), "red", [p])
    mr.m = match
    with pytest.raises(ApiError):
        await svc.record_internal_match_result(
            mid, NOW, NOW + timedelta(seconds=60), "red", [{**p, "user_id": uuid.uuid4()}]
        )
    with pytest.raises(ApiError):
        await svc.record_internal_match_result(
            mid, NOW, NOW + timedelta(seconds=60), "red", [{**p, "shots_hit": 20}]
        )

    # happy path with user_obj present
    db_int = FakeAsyncSession(
        responses=[None, None, None],
        gets={(User, u.id): u},
    )
    mr2 = FakeMatchRepo(db_int)
    closer = FakeRoomCloser()
    svc2 = MatchService(mr2, closer, cfg)  # type: ignore[arg-type]
    res = await svc2.record_internal_match_result(
        mid, NOW, NOW + timedelta(seconds=60), "red", [p]
    )
    assert res["idempotent_replay"] is False
    assert closer.closed == ["ABC234"]

    # idempotent replay & conflicting replay
    replay = await svc2.record_internal_match_result(
        mid, NOW, NOW + timedelta(seconds=60), "red", [p]
    )
    assert replay["idempotent_replay"] is True
    with pytest.raises(ApiError) as exc_c:
        await svc2.record_internal_match_result(
            mid, NOW, NOW + timedelta(seconds=60), "blue", [p]
        )
    assert exc_c.value.status_code == 409


@pytest.mark.asyncio
async def test_auth_service_all_paths() -> None:
    with pytest.raises(ApiError):
        await AppleIdentityVerifier().verify("tok")
    with pytest.raises(ApiError):
        await GooglePlayGamesIdentityVerifier().verify("tok")
    with pytest.raises(ApiError):
        await FakeIdentityVerifier().verify("bad")

    u = _user()
    fam = uuid.uuid4()
    rt = RefreshToken(
        id=uuid.uuid4(),
        user_id=u.id,
        family_id=fam,
        token_hash="h",
        issued_at=NOW,
        expires_at=NOW + timedelta(hours=1),
        revoked_at=None,
        replaced_by=None,
    )

    class FakeAuthRepo:
        def __init__(self) -> None:
            self.user: User | None = u
            self.rt: RefreshToken | None = rt
            self.ident: AuthIdentity | None = None
            self.revoked_families: list[uuid.UUID] = []
            self.deleted = False

        async def create_user(self, *_a: Any) -> User:
            return u

        async def get_user(self, _uid: uuid.UUID) -> User | None:
            return self.user

        async def create_refresh_token(self, *_a: Any) -> RefreshToken:
            return RefreshToken(
                id=uuid.uuid4(),
                user_id=u.id,
                family_id=fam,
                token_hash="new",
                issued_at=NOW,
                expires_at=NOW + timedelta(hours=1),
            )

        async def get_refresh_by_hash_for_update(self, _h: str) -> RefreshToken | None:
            return self.rt

        async def revoke_family(self, fid: uuid.UUID, _now: datetime) -> None:
            self.revoked_families.append(fid)

        async def get_identity(self, *_a: Any) -> AuthIdentity | None:
            return self.ident

        async def create_identity(self, *_a: Any) -> AuthIdentity:
            return AuthIdentity(
                id=uuid.uuid4(),
                user_id=u.id,
                provider="fake",
                provider_subject="s1",
                created_at=NOW,
            )

        async def anonymize_and_delete_user(self, *_a: Any) -> None:
            self.deleted = True

    cfg = _settings()
    tokens = AccessTokenService(["s" * 32], "k1", "iss", "aud", 900)
    repo = FakeAuthRepo()
    svc = AuthService(repo, tokens, cfg, {"fake": FakeIdentityVerifier()})  # type: ignore[arg-type]

    g = await svc.guest_login("ios", "Alpha", "ua", NOW)
    assert "access_token" in g

    # refresh happy path
    r = await svc.refresh("raw-token-1234567890", "ua", NOW)
    assert "access_token" in r

    # grace window (409) and reuse detection (401 + revoke)
    with pytest.raises(ApiError) as e_grace:
        await svc.refresh("raw-token-1234567890", "ua", NOW + timedelta(seconds=2))
    assert e_grace.value.status_code == 409
    with pytest.raises(ApiError) as e_reuse:
        await svc.refresh("raw-token-1234567890", "ua", NOW + timedelta(seconds=60))
    assert e_reuse.value.status_code == 401 and repo.revoked_families

    # invalid refresh & deleted user
    repo.rt = None
    with pytest.raises(ApiError):
        await svc.refresh("missing", "ua", NOW)
    repo.rt = RefreshToken(
        id=uuid.uuid4(),
        user_id=u.id,
        family_id=fam,
        token_hash="h",
        issued_at=NOW,
        expires_at=NOW + timedelta(hours=1),
    )
    repo.user = None
    with pytest.raises(ApiError):
        await svc.refresh("x", "ua", NOW)
    repo.user = u

    await svc.logout("x", NOW)
    await svc.delete_me(u.id, NOW)
    assert repo.deleted is True

    # link & login identity
    assert (await svc.link_identity(u.id, "fake", "fake:alice", NOW))["linked"] is True
    repo.ident = AuthIdentity(
        id=uuid.uuid4(),
        user_id=u.id,
        provider="fake",
        provider_subject="alice",
        created_at=NOW,
    )
    assert (await svc.link_identity(u.id, "fake", "fake:alice", NOW))["linked"] is True
    assert "access_token" in await svc.login_identity("fake", "fake:alice", "ua", NOW)
    repo.ident.user_id = uuid.uuid4()
    with pytest.raises(ApiError):
        await svc.link_identity(u.id, "fake", "fake:alice", NOW)
    repo.user = None
    with pytest.raises(ApiError):
        await svc.login_identity("fake", "fake:alice", "ua", NOW)
    repo.ident = None
    with pytest.raises(ApiError):
        await svc.login_identity("fake", "fake:alice", "ua", NOW)
    with pytest.raises(ApiError):
        await svc.login_identity("unknown", "tok", "ua", NOW)

    prod_cfg = _settings(
        app_env="production",
        jwt_secret_keys="a" * 32,
        service_keys="svc:" + "b" * 32,
    )
    prod_svc = AuthService(repo, tokens, prod_cfg, {})  # type: ignore[arg-type]
    with pytest.raises(ApiError):
        await prod_svc.login_identity("fake", "fake:alice", "ua", NOW)


@pytest.mark.asyncio
async def test_rate_limiter_and_repositories() -> None:
    # No redis fail open & fail closed
    assert (await RateLimiter(None).check("k", 5, 60)).allowed is True
    with pytest.raises(ApiError):
        await RateLimiter(None).check("k", 5, 60, fail_closed=True)

    # Redis allowed & denied & error
    fr = FakeRedis(script_results=[[1, 0, 4], [0, 12, 0]])
    rl = RateLimiter(fr)
    ok = await rl.check("k", 5, 60)
    assert ok.allowed is True and ok.remaining == 4
    blocked = await rl.check("k", 5, 60)
    assert blocked.allowed is False and blocked.retry_after_s == 12

    err_rl = RateLimiter(FakeRedis(raise_on_script=RuntimeError("down")))
    assert (await err_rl.check("k", 5, 60)).allowed is True
    with pytest.raises(ApiError):
        await err_rl.check("k", 5, 60, fail_closed=True)

    # RedisRoomRepository
    rr = FakeRedis(
        script_results=[
            [b"OK", b"ABC234"],
            [b"OK", b"none"],
            [b"OK"],
            [b"OK"],
            [b"OK"],
            [b"OK"],
        ]
    )
    rr.hashes["room:ABC234"] = {
        b"code": b"ABC234",
        b"mode": b"ffa",
        b"state": b"lobby",
        b"host_id": b"u1",
        b"capacity": b"4",
        b"created_at": b"100.0",
        b"match_server": b'{"host":"127.0.0.1","port":7777}',
        b"match_id": b"",
    }
    rr.hashes["room:ABC234:players"] = {
        b"u1": b'{"display_name":"P1","team":"none","ready":false}',
    }
    rr.ttls["room:ABC234"] = 300
    repo = RedisRoomRepository(rr)
    assert await repo.create_room("ABC234", "u1", "P1", "ffa", 4, {"host": "x"}, 60) == (
        "OK",
        "ABC234",
    )
    assert await repo.join_room("ABC234", "u2", "P2", 60) == ("OK", "none")
    assert await repo.leave_room("ABC234", "u2", 60) == "OK"
    assert await repo.set_ready("ABC234", "u1", True, 60) == "OK"
    assert await repo.start_room("ABC234", "u1", "m1", 600) == "OK"
    await repo.close_room("ABC234")
    got = await repo.get_room("ABC234")
    assert got is not None and got["capacity"] == 4
    assert await repo.get_room("MISSING") is None

    # AuthRepository
    u = _user()
    ar = AuthRepository(
        FakeAsyncSession(
            responses=[
                u,
                None,
                None,
                None,
                None,
                None,
                None,
                None,
                FakeResult(rowcount=3),
            ]
        )  # type: ignore[arg-type]
    )
    await ar.create_user("A", "guest", NOW)
    assert await ar.get_user(u.id) is u
    await ar.create_refresh_token(u.id, uuid.uuid4(), "h", NOW, 60, "ua")
    await ar.get_refresh_by_hash_for_update("h")
    await ar.revoke_family(uuid.uuid4(), NOW)
    await ar.revoke_all_user_tokens(u.id, NOW)
    await ar.get_identity("fake", "s")
    await ar.create_identity(u.id, "fake", "s", "e@x.com", True, NOW)
    await ar.anonymize_and_delete_user(u.id, NOW)
    assert await ar.purge_expired_or_revoked_tokens(NOW) == 3

    # MatchRepository
    db_m = FakeAsyncSession(
        responses=[
            [_weapon("pistol")],
            _weapon("pistol"),
            [(2, 10, 5, 40, 20)],
            None,
            None,
            None,
            None,
            None,
            None,
            [],
            None,
        ]
    )
    mr = MatchRepository(db_m)  # type: ignore[arg-type]
    assert len(await mr.get_weapon_catalog()) == 1
    assert await mr.get_weapon("pistol") is not None
    agg = await mr.get_user_stats_aggregate(u.id)
    assert agg["kd"] == 2.0 and agg["accuracy"] == 0.5
    await mr.upsert_loadout(u.id, 1, "pistol", "emp_grenade", "default")
    lo = UserLoadout(
        id=uuid.uuid4(),
        user_id=u.id,
        slot_index=1,
        weapon_id="pistol",
        tactical_item="emp_grenade",
        skin_id="default",
    )
    await MatchRepository(FakeAsyncSession(responses=[lo])).upsert_loadout(  # type: ignore[arg-type]
        u.id, 1, "smg", "rocket", "default"
    )
    await mr.create_match_with_roster(uuid.uuid4(), "ffa", "ABC234", NOW, [(u.id, "none")])
    await mr.get_match_for_update(uuid.uuid4())
    await mr.get_match_stats(uuid.uuid4())
    await mr.add_user_xp(u.id, 0)
    await mr.add_user_xp(u.id, 50)


def test_player_inventory_model_import() -> None:
    pi = PlayerInventory(
        id=uuid.uuid4(),
        user_id=uuid.uuid4(),
        item_type="weapon",
        item_id="pistol",
        source="starter",
        acquired_at=NOW,
    )
    assert pi.item_id == "pistol"
    with patch("app.db.session.create_async_engine") as mk:
        mk.return_value = object()
        from app.db.session import create_engine_and_sessionmaker

        eng, _ = create_engine_and_sessionmaker(_settings())
        assert eng is not None
