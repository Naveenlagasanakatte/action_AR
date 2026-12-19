from fastapi.testclient import TestClient

from app.config import Settings
from app.main import create_app


def test_health_returns_ok_with_version_and_uptime():
    app = create_app(Settings(app_version="0.1.0-test"), init_infra=False)
    with TestClient(app) as client:
        resp = client.get("/health")

    assert resp.status_code == 200
    body = resp.json()
    assert body["status"] == "ok"
    assert body["version"] == "0.1.0-test"
    assert isinstance(body["uptime_s"], float)
    assert "X-Request-ID" in resp.headers


def test_ready_returns_200_when_postgres_and_redis_healthy():
    app = create_app(Settings(), init_infra=False)

    async def ok_check(_settings):
        return True

    app.state.check_postgres = ok_check
    app.state.check_redis = ok_check

    with TestClient(app) as client:
        resp = client.get("/ready")

    assert resp.status_code == 200
    assert resp.json() == {"status": "ready", "postgres": True, "redis": True}


def test_ready_returns_503_when_dependency_fails():
    app = create_app(Settings(), init_infra=False)

    async def ok_check(_settings):
        return True

    async def fail_check(_settings):
        raise ConnectionError("unreachable")

    app.state.check_postgres = fail_check
    app.state.check_redis = ok_check

    with TestClient(app) as client:
        resp = client.get("/ready")

    assert resp.status_code == 503
    assert resp.json() == {"status": "not_ready", "postgres": False, "redis": True}
