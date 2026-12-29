import hashlib
import hmac
import uuid
from collections.abc import AsyncGenerator
from datetime import UTC, datetime, timedelta
from typing import Any
from unittest.mock import patch

import pytest
from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric import ed25519, rsa
from fastapi.testclient import TestClient
from starlette.requests import Request

from app.config import Settings
from app.db.models import User, UserLoadout, WeaponCatalog
from app.deps import (
    Clock,
    get_auth_service,
    get_client_ip,
    get_current_user,
    get_db_session,
    get_match_service,
    get_rate_limiter,
    get_room_service,
)
from app.errors import ApiError
from app.main import _load_ticket_service, create_app
from app.routers import health
from app.services.rate_limiter import RateLimitResult

NOW = datetime.now(UTC).replace(microsecond=0)


class _FixedClock(Clock):
    def now(self) -> datetime:
        return NOW


class _DummyResult:
    def __init__(self, rows: list[Any] | None = None) -> None:
        self._rows = list(rows or [])

    def all(self) -> list[Any]:
        return list(self._rows)

    def one(self) -> Any:
        return self._rows[0]

    def scalar_one_or_none(self) -> Any:
        return self._rows[0] if self._rows else None

    def scalars(self) -> "_DummyResult":
        return self


class _DummyDB:
    def __init__(self, responses: list[Any] | None = None) -> None:
        self._responses = list(responses or [])
        self.added: list[Any] = []
        self.committed = 0
        self.rolled_back = 0

    async def execute(self, _stmt: Any) -> _DummyResult:
        if not self._responses:
            return _DummyResult([])
        item = self._responses.pop(0)
        if isinstance(item, list):
            return _DummyResult(item)
        return _DummyResult([item] if item is not None else [])

    def add(self, obj: Any) -> None:
        self.added.append(obj)

    async def flush(self) -> None:
        return None

    async def commit(self) -> None:
        self.committed += 1

    async def rollback(self) -> None:
        self.rolled_back += 1


class _AllowLimiter:
    def __init__(self, allow_map: dict[str, bool] | None = None) -> None:
        self.allow_map = allow_map or {}

    async def check(
        self,
        key: str,
        limit: int,
        _window: int,
        fail_closed: bool = False,
    ) -> RateLimitResult:
        for prefix, allowed in self.allow_map.items():
            if key.startswith(prefix):
                return RateLimitResult(allowed, 5 if not allowed else 0, 1 if allowed else 0, limit)
        return RateLimitResult(True, 0, limit - 1, limit)


class _FakeAuthSvc:
    async def guest_login(self, _p: str, name: str | None, *_a: Any) -> dict[str, Any]:
        if name == "badname":
            raise ValueError("bad display name")
        return {"access_token": "tok", "refresh_token": "r" * 20}

    async def refresh(self, *_a: Any) -> dict[str, Any]:
        return {"access_token": "tok2"}

    async def logout(self, *_a: Any) -> None:
        return None

    async def link_identity(self, *_a: Any) -> dict[str, Any]:
        return {"linked": True}

    async def login_identity(self, *_a: Any) -> dict[str, Any]:
        return {"access_token": "tok3"}

    async def delete_me(self, *_a: Any) -> None:
        return None


class _FakeRoomSvc:
    async def create_room(self, *_a: Any) -> dict[str, Any]:
        return {"code": "ABC234"}

    async def join_room(self, *_a: Any) -> dict[str, Any]:
        return {"code": "ABC234"}

    async def get_room_view(self, code: str, *_a: Any) -> dict[str, Any]:
        if code == "MISS00":
            from app.errors import ErrorCode

            raise ApiError(404, ErrorCode.ROOM_NOT_FOUND, "Not Found", "missing")
        return {"code": code}

    async def leave_room(self, *_a: Any) -> dict[str, Any]:
        return {"left": True}

    async def set_ready(self, *_a: Any) -> dict[str, Any]:
        return {"ready": True}

    async def start_room(self, *_a: Any) -> dict[str, Any]:
        return {"match_id": "m1"}

    async def get_ticket(self, *_a: Any) -> dict[str, Any]:
        return {"ticket": "t1"}

    async def get_qr(self, code: str, fmt: str) -> tuple[str, str]:
        if fmt == "svg":
            return "image/svg+xml", "<svg/>"
        return "application/json", f"lightwars://join?c={code}"


class _FakeMatchSvc:
    async def record_solo_complete(self, *_a: Any) -> dict[str, Any]:
        return {"match_id": "m1", "xp_awarded": 50}

    async def record_internal_match_result(self, mid: uuid.UUID, *_a: Any) -> dict[str, Any]:
        return {"match_id": str(mid), "idempotent_replay": False}


def _test_settings(**overrides: Any) -> Settings:
    data: dict[str, Any] = {
        "app_env": "test",
        "jwt_secret_keys": "test-secret-012345678901234567890123",
        "jwt_active_kid": "k1",
        "service_keys": "match-server-1:svc-secret-0123456789",
        "trusted_proxies": "10.0.0.0/8",
    }
    data.update(overrides)
    return Settings(**data)


def _make_user() -> User:
    return User(
        id=uuid.uuid4(),
        display_name="RouterUser",
        auth_provider="guest",
        xp=100,
        coins=500,
        active_loadout_slot=1,
        created_at=NOW,
        updated_at=NOW,
    )


def _build_client(
    user: User | None = None,
    db: _DummyDB | None = None,
    allow_map: dict[str, bool] | None = None,
    settings: Settings | None = None,
) -> TestClient:
    cfg = settings or _test_settings()
    app = create_app(settings=cfg, init_infra=False)
    app.state.clock = _FixedClock()
    active_user = user or _make_user()
    active_db = db or _DummyDB()

    async def _db_override() -> AsyncGenerator[_DummyDB, None]:
        yield active_db

    async def _user_override() -> User:
        return active_user

    app.dependency_overrides[get_db_session] = _db_override
    app.dependency_overrides[get_current_user] = _user_override
    app.dependency_overrides[get_auth_service] = lambda: _FakeAuthSvc()
    app.dependency_overrides[get_room_service] = lambda: _FakeRoomSvc()
    app.dependency_overrides[get_match_service] = lambda: _FakeMatchSvc()
    app.dependency_overrides[get_rate_limiter] = lambda: _AllowLimiter(allow_map)
    return TestClient(app)


def test_load_ticket_service_variants(tmp_path: Any) -> None:
    ed_key = ed25519.Ed25519PrivateKey.generate()
    ed_pem = ed_key.private_bytes(
        serialization.Encoding.PEM,
        serialization.PrivateFormat.PKCS8,
        serialization.NoEncryption(),
    )
    p_ed = tmp_path / "ed.pem"
    p_ed.write_bytes(ed_pem)
    svc = _load_ticket_service(_test_settings(ticket_private_key_path=str(p_ed)))
    assert svc.jwks()["keys"]

    rsa_key = rsa.generate_private_key(public_exponent=65537, key_size=2048)
    rsa_pem = rsa_key.private_bytes(
        serialization.Encoding.PEM,
        serialization.PrivateFormat.PKCS8,
        serialization.NoEncryption(),
    )
    p_rsa = tmp_path / "rsa.pem"
    p_rsa.write_bytes(rsa_pem)
    with pytest.raises(RuntimeError, match="Ed25519"):
        _load_ticket_service(_test_settings(ticket_private_key_path=str(p_rsa)))

    with pytest.raises(RuntimeError, match="required in production"):
        _load_ticket_service(
            _test_settings(
                app_env="production",
                jwt_secret_keys="a" * 32,
                service_keys="svc:" + "b" * 32,
                ticket_private_key_path="",
            )
        )


def test_get_client_ip_and_payload_limit() -> None:
    cfg = _test_settings()
    app = create_app(settings=cfg, init_infra=False)

    def _req(host: str, xff: str | None = None) -> Request:
        headers = [(b"x-forwarded-for", xff.encode())] if xff else []
        scope = {
            "type": "http",
            "method": "GET",
            "path": "/health",
            "headers": headers,
            "client": (host, 1234),
            "app": app,
        }
        return Request(scope)

    assert get_client_ip(_req("10.1.2.3", "203.0.113.5, 10.1.2.3")) == "203.0.113.5"
    assert get_client_ip(_req("192.168.1.5", "203.0.113.5")) == "192.168.1.5"
    assert get_client_ip(_req("not-an-ip", "203.0.113.5")) == "not-an-ip"

    client = TestClient(app)
    r413 = client.post(
        "/v1/auth/guest",
        content=b"x" * 17000,
        headers={"Content-Type": "application/json"},
    )
    assert r413.status_code == 413


@pytest.mark.asyncio
async def test_deps_session_and_current_user() -> None:
    cfg = _test_settings()
    app = create_app(settings=cfg, init_infra=False)
    app.state.clock = _FixedClock()
    db = _DummyDB()

    class _Maker:
        def __call__(self) -> "_Maker":
            return self

        async def __aenter__(self) -> _DummyDB:
            return db

        async def __aexit__(self, *_a: Any) -> None:
            return None

    app.state.session_maker = _Maker()
    req = Request(
        {
            "type": "http",
            "method": "GET",
            "path": "/",
            "headers": [],
            "app": app,
        }
    )

    gen = get_db_session(req)
    assert await anext(gen) is db
    with pytest.raises(StopAsyncIteration):
        await anext(gen)
    assert db.committed == 1

    gen_err = get_db_session(req)
    await anext(gen_err)
    with pytest.raises(RuntimeError):
        await gen_err.athrow(RuntimeError("fail"))
    assert db.rolled_back == 1

    with pytest.raises(ApiError):
        await get_current_user(req, None, db, _FixedClock())  # type: ignore[arg-type]

    from fastapi.security import HTTPAuthorizationCredentials

    with pytest.raises(ApiError):
        await get_current_user(
            req,
            HTTPAuthorizationCredentials(scheme="Bearer", credentials="bad-jwt"),
            db,  # type: ignore[arg-type]
            _FixedClock(),
        )

    expired_tok = app.state.access_tokens.issue(str(uuid.uuid4()), NOW - timedelta(hours=2))
    with pytest.raises(ApiError) as exc_exp:
        await get_current_user(
            req,
            HTTPAuthorizationCredentials(scheme="Bearer", credentials=expired_tok),
            db,  # type: ignore[arg-type]
            _FixedClock(),
        )
    assert exc_exp.value.status_code == 401

    u = _make_user()
    valid_tok = app.state.access_tokens.issue(str(u.id), NOW)
    # missing user
    with pytest.raises(ApiError):
        await get_current_user(
            req,
            HTTPAuthorizationCredentials(scheme="Bearer", credentials=valid_tok),
            _DummyDB([None]),  # type: ignore[arg-type]
            _FixedClock(),
        )
    # valid user
    got_u = await get_current_user(
        req,
        HTTPAuthorizationCredentials(scheme="Bearer", credentials=valid_tok),
        _DummyDB([u]),  # type: ignore[arg-type]
        _FixedClock(),
    )
    assert got_u.id == u.id


def test_auth_and_matches_routers() -> None:
    c = _build_client()
    assert (
        c.post("/v1/auth/guest", json={"platform": "ios", "app_version": "1.0"}).status_code == 200
    )
    assert (
        c.post(
            "/v1/auth/guest",
            json={"platform": "ios", "app_version": "1.0", "display_name": "badname"},
        ).status_code
        == 422
    )
    assert c.post("/v1/auth/refresh", json={"refresh_token": "r" * 20}).status_code == 200
    assert c.post("/v1/auth/logout", json={"refresh_token": "r" * 20}).status_code == 200
    assert (
        c.post("/v1/auth/link", json={"provider": "fake", "credential": "fake:abc"}).status_code
        == 200
    )
    assert (
        c.post("/v1/auth/login", json={"provider": "fake", "credential": "fake:abc"}).status_code
        == 200
    )

    c_rl = _build_client(allow_map={"guest:ip:": False})
    assert (
        c_rl.post("/v1/auth/guest", json={"platform": "ios", "app_version": "1.0"}).status_code
        == 429
    )

    # matches router
    assert (
        c.post(
            "/v1/matches/solo/complete",
            json={
                "wave_reached": 2,
                "kills": 5,
                "shots_fired": 10,
                "shots_hit": 5,
                "duration_s": 60,
            },
        ).status_code
        == 200
    )

    c_ip = _build_client(settings=_test_settings(internal_allowed_ips="10.9.9.9"))
    assert c_ip.post(f"/internal/matches/{uuid.uuid4()}/result", json={}).status_code == 403

    mid = uuid.uuid4()
    body = (
        f'{{"started_at":"{NOW.isoformat()}","ended_at":"{NOW.isoformat()}",'
        f'"winner_team":null,"players":[{{"user_id":"{uuid.uuid4()}","team_id":"none",'
        f'"kills":1,"deaths":0,"shots_fired":2,"shots_hit":1,"flagged":false}}]}}'
    ).encode()
    ts = str(int(NOW.timestamp()))
    sig = hmac.new(b"svc-secret-0123456789", ts.encode() + b"." + body, hashlib.sha256).hexdigest()
    r = c.post(
        f"/internal/matches/{mid}/result",
        content=body,
        headers={
            "Content-Type": "application/json",
            "X-Service-Id": "match-server-1",
            "X-Timestamp": ts,
            "X-Signature": sig,
        },
    )
    assert r.status_code == 200


def test_rooms_weapons_leaderboards_iap_me_routers() -> None:
    u = _make_user()
    lo = UserLoadout(
        id=uuid.uuid4(),
        user_id=u.id,
        slot_index=1,
        weapon_id="pistol",
        tactical_item="emp_grenade",
        skin_id="default",
    )
    w = WeaponCatalog(
        weapon_id="pistol",
        display_name="Pistol",
        damage=20,
        fire_rate_ms=300,
        mag_size=12,
        reload_ms=1200,
        unlock_level=1,
        unlock_cost_coins=0,
        is_available=True,
    )

    # rooms
    c = _build_client(user=u)
    assert c.post("/v1/rooms", json={"mode": "ffa", "capacity": 4}).status_code == 200
    assert c.post("/v1/rooms/ABC234/join").status_code == 200
    assert c.get("/v1/rooms/ABC234").status_code == 200
    assert c.get("/v1/rooms/MISS00").status_code == 404
    assert c.post("/v1/rooms/ABC234/leave").status_code == 200
    assert c.post("/v1/rooms/ABC234/ready", json={"ready": True}).status_code == 200
    assert c.post("/v1/rooms/ABC234/start").status_code == 200
    assert c.get("/v1/rooms/ABC234/ticket").status_code == 200
    assert c.get("/v1/rooms/ABC234/qr?format=json").status_code == 200
    assert c.get("/v1/rooms/ABC234/qr?format=svg").headers["content-type"].startswith(
        "image/svg+xml"
    )

    assert (
        _build_client(allow_map={"room_create:": False})
        .post("/v1/rooms", json={"mode": "ffa", "capacity": 4})
        .status_code
        == 429
    )
    assert (
        _build_client(allow_map={"room_join:": False}).post("/v1/rooms/ABC234/join").status_code
        == 429
    )
    assert (
        _build_client(allow_map={"room_get:": False}).get("/v1/rooms/ABC234").status_code == 429
    )
    assert (
        _build_client(allow_map={"room_404:": False}).get("/v1/rooms/MISS00").status_code == 429
    )

    # weapons list + ETag 304 + unlock
    cw = _build_client(user=u, db=_DummyDB([[w]]))
    rw1 = cw.get("/v1/weapons")
    assert rw1.status_code == 200
    etag = rw1.headers["etag"]
    cw304 = _build_client(user=u, db=_DummyDB([[w]]))
    assert cw304.get("/v1/weapons", headers={"If-None-Match": etag}).status_code == 304
    assert (
        _build_client(user=u, db=_DummyDB([[], w, []]))
        .post("/v1/weapons/pistol/unlock")
        .status_code
        == 200
    )

    # leaderboards
    assert (
        _build_client(user=u, db=_DummyDB([[]])).get("/v1/leaderboards/global").status_code == 200
    )
    assert _build_client(user=u, db=_DummyDB([[]])).get("/v1/leaderboards/daily").status_code == 200
    assert (
        _build_client(user=u, db=_DummyDB([[]])).get("/v1/leaderboards/weekly").status_code == 200
    )
    assert _build_client(user=u, db=_DummyDB([None])).get("/v1/leaderboards/me").status_code == 200

    # iap
    assert c.get("/v1/iap/products").status_code == 200
    iap_body = {
        "platform": "sandbox",
        "product_id": "com.lightwars.skin.solar_flare",
        "store_transaction_id": "tx-1",
        "receipt_or_token": "OK-1",
    }
    assert (
        _build_client(user=u, db=_DummyDB([None, None, []]))
        .post("/v1/iap/verify", json=iap_body)
        .status_code
        == 200
    )
    assert (
        _build_client(user=u, db=_DummyDB([None, None, []]))
        .post(
            "/v1/iap/restore",
            json={
                "platform": "sandbox",
                "receipts": [
                    {
                        "product_id": "com.lightwars.skin.solar_flare",
                        "store_transaction_id": "tx-2",
                        "receipt_or_token": "OK-2",
                    }
                ],
            },
        )
        .status_code
        == 200
    )
    assert (
        _build_client(user=u)
        .post("/v1/iap/verify", json={**iap_body, "platform": "apple"})
        .status_code
        == 503
    )
    assert (
        _build_client(user=u)
        .post("/v1/iap/verify", json={**iap_body, "platform": "google"})
        .status_code
        == 503
    )

    # /v1/me endpoints
    assert c.get("/v1/me").status_code == 200
    assert c.patch("/v1/me", json={"display_name": "NewName"}).status_code == 200
    assert c.patch("/v1/me", json={"display_name": "!!!"}).status_code == 422
    assert c.delete("/v1/me").status_code == 200
    assert _build_client(user=u, db=_DummyDB([[w]])).get("/v1/me/progression").status_code == 200
    assert (
        _build_client(user=u, db=_DummyDB([[(1, 3, 1, 10, 5)]])).get("/v1/me/stats").status_code
        == 200
    )
    assert (
        _build_client(user=u, db=_DummyDB([[], [], [(0, 0, 0, 0, 0)], []]))
        .get("/v1/me/profile")
        .status_code
        == 200
    )
    assert _build_client(user=u, db=_DummyDB([[], []])).get("/v1/me/inventory").status_code == 200
    assert _build_client(user=u, db=_DummyDB([[]])).get("/v1/me/rewards").status_code == 200
    assert (
        _build_client(user=u, db=_DummyDB([None]))
        .post("/v1/me/rewards/claim", json={"reward_id": str(uuid.uuid4())})
        .status_code
        == 404
    )
    assert (
        _build_client(user=u, db=_DummyDB([lo, None, None])).get("/v1/me/loadouts").status_code
        == 200
    )
    assert (
        _build_client(user=u, db=_DummyDB([None])).get("/v1/me/loadouts/current").status_code == 200
    )
    assert (
        _build_client(user=u, db=_DummyDB([lo])).get("/v1/me/loadouts/current").status_code == 200
    )
    owned = [("weapon", "pistol"), ("tactical", "emp_grenade"), ("skin", "default")]
    assert (
        _build_client(user=u, db=_DummyDB([[], owned, w, lo]))
        .put("/v1/me/loadouts/current", json={"weapon_id": "pistol"})
        .status_code
        == 200
    )
    assert c.get("/v1/me/loadouts/9").status_code == 422
    assert _build_client(user=u, db=_DummyDB([None])).get("/v1/me/loadouts/1").status_code == 200
    assert _build_client(user=u, db=_DummyDB([lo])).get("/v1/me/loadouts/1").status_code == 200
    assert (
        _build_client(user=u, db=_DummyDB([[], owned, w, lo]))
        .put("/v1/me/loadouts/1", json={"weapon_id": "pistol"})
        .status_code
        == 200
    )


@pytest.mark.asyncio
async def test_health_check_functions() -> None:
    cfg = _test_settings()

    class _FakePgConn:
        async def execute(self, _q: str) -> None:
            return None

        async def close(self) -> None:
            return None

    class _FakeAsyncpg:
        @staticmethod
        async def connect(**_kw: Any) -> _FakePgConn:
            return _FakePgConn()

    class _FakeRedisClient:
        async def ping(self) -> bool:
            return True

        async def aclose(self) -> None:
            return None

    with patch.dict("sys.modules", {"asyncpg": _FakeAsyncpg}):
        assert await health.check_postgres(cfg) is True

    with patch("redis.asyncio.Redis", return_value=_FakeRedisClient()):
        assert await health.check_redis(cfg) is True
