import logging
import uuid
from datetime import UTC, datetime, timedelta

import pytest
from fastapi.testclient import TestClient

from app.config import Settings
from app.deps import Clock, get_auth_service, get_clock, get_db_session, get_rate_limiter
from app.main import create_app
from app.services.auth_service import AuthService, FakeIdentityVerifier
from app.services.rate_limiter import RateLimitResult


class FakeUser:
    def __init__(self, uid: uuid.UUID, name: str, provider: str = "guest"):
        self.id = uid
        self.display_name = name
        self.auth_provider = provider
        self.xp = 0
        self.coins = 0
        self.deleted_at = None
        self.updated_at = datetime.now(UTC)


class FakeRefreshRow:
    def __init__(self, user_id, family_id, token_hash, now, ttl):
        self.id = uuid.uuid4()
        self.user_id = user_id
        self.family_id = family_id
        self.token_hash = token_hash
        self.issued_at = now
        self.expires_at = now + timedelta(seconds=ttl)
        self.revoked_at = None
        self.replaced_by = None


class InMemAuthRepo:
    def __init__(self):
        self.users = {}
        self.tokens = {}
        self.identities = {}

    async def create_user(self, name, provider, now):
        u = FakeUser(uuid.uuid4(), name, provider)
        self.users[u.id] = u
        return u

    async def get_user(self, uid):
        return self.users.get(uid)

    async def create_refresh_token(self, uid, fid, thash, now, ttl, ua):
        r = FakeRefreshRow(uid, fid, thash, now, ttl)
        self.tokens[thash] = r
        return r

    async def get_refresh_by_hash_for_update(self, thash):
        return self.tokens.get(thash)

    async def revoke_family(self, fid, now):
        for r in self.tokens.values():
            if r.family_id == fid and r.revoked_at is None:
                r.revoked_at = now

    async def get_identity(self, provider, subject):
        return self.identities.get((provider, subject))

    async def create_identity(self, uid, provider, subject, email, verified, now):
        obj = type(
            "Ident",
            (),
            {"user_id": uid, "provider": provider, "provider_subject": subject},
        )()
        self.identities[(provider, subject)] = obj
        return obj

    async def anonymize_and_delete_user(self, uid, now):
        u = self.users[uid]
        u.display_name = "Deleted player"
        u.deleted_at = now
        for r in self.tokens.values():
            if r.user_id == uid:
                r.revoked_at = now


def test_production_refuses_weak_jwt_secret():
    with pytest.raises(RuntimeError):
        create_app(Settings(app_env="production", jwt_secret_keys="short"), init_infra=False)


def test_auth_lifecycle_grace_reuse_and_rfc7807_validation(caplog):
    app = create_app(Settings(app_env="development"), init_infra=False)
    repo = InMemAuthRepo()
    fake_clock = type(
        "FakeClock",
        (Clock,),
        {"t": datetime(2026, 12, 19, 12, 0, 0, tzinfo=UTC), "now": lambda self: self.t},
    )()

    async def _db():
        yield None

    async def _auth_svc():
        return AuthService(
            repo,
            app.state.access_tokens,
            app.state.settings,
            {"fake": FakeIdentityVerifier()},
        )

    class AllowAllLimiter:
        async def check(self, key, limit, window_seconds, fail_closed=False):
            return RateLimitResult(True, 0, limit - 1, limit)

    app.dependency_overrides[get_db_session] = _db
    app.dependency_overrides[get_auth_service] = _auth_svc
    app.dependency_overrides[get_clock] = lambda: fake_clock
    app.dependency_overrides[get_rate_limiter] = lambda: AllowAllLimiter()

    with caplog.at_level(logging.INFO):
        with TestClient(app) as client:
            # Extra field -> 422 RFC 7807 problem+json
            bad = client.post(
                "/v1/auth/guest",
                json={"platform": "android", "app_version": "0.1", "forged_admin": True},
            )
            assert bad.status_code == 422
            assert bad.headers["content-type"].startswith("application/problem+json")
            assert bad.json()["code"] == "validation_error"

            # Guest creation
            g = client.post(
                "/v1/auth/guest",
                json={"platform": "android", "app_version": "0.1", "display_name": "TesterOne"},
            )
            assert g.status_code == 200
            r1 = g.json()["refresh_token"]

            # Rotate refresh token
            ref1 = client.post("/v1/auth/refresh", json={"refresh_token": r1})
            assert ref1.status_code == 200
            r2 = ref1.json()["refresh_token"]

            # Reuse within 10s grace -> 409 refresh_in_flight
            fake_clock.t += timedelta(seconds=3)
            grace = client.post("/v1/auth/refresh", json={"refresh_token": r1})
            assert grace.status_code == 409
            assert grace.json()["code"] == "refresh_in_flight"

            # Reuse after 10s grace -> 401 token_reuse_detected & family revoked
            fake_clock.t += timedelta(seconds=15)
            reuse = client.post("/v1/auth/refresh", json={"refresh_token": r1})
            assert reuse.status_code == 401
            assert reuse.json()["code"] == "token_reuse_detected"

            # Newest token r2 is now also revoked
            after_revoke = client.post("/v1/auth/refresh", json={"refresh_token": r2})
            assert after_revoke.status_code == 401

            # Ensure no tokens leaked into logs
            assert r1 not in caplog.text
            assert r2 not in caplog.text


def test_config_jwks_and_hmac_verification():
    app = create_app(Settings(app_env="development"), init_infra=False)

    async def _db():
        yield None

    app.dependency_overrides[get_db_session] = _db
    with TestClient(app) as client:
        cfg = client.get("/v1/config")
        assert cfg.status_code == 200
        assert "server_time" in cfg.json()

        jwks = client.get("/.well-known/jwks.json")
        assert jwks.status_code == 200
        assert jwks.json()["keys"][0]["crv"] == "Ed25519"

        # Bad HMAC rejected on internal endpoint
        bad_hmac = client.post(
            "/internal/matches/11111111-1111-4111-8111-111111111111/result",
            json={},
        )
        assert bad_hmac.status_code == 401
