import sys
from pathlib import Path

from fastapi.testclient import TestClient

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from app.deps import get_db_session
from app.main import create_app


def test_prometheus_metrics_endpoint_records_requests():
    app = create_app(init_infra=False)
    client = TestClient(app)

    r_cfg = client.get("/v1/config")
    assert r_cfg.status_code == 200
    assert "X-Request-ID" in r_cfg.headers

    r_met = client.get("/metrics")
    assert r_met.status_code == 200
    assert "lightwars_http_requests_total" in r_met.text
    assert 'route="/v1/config"' in r_met.text


def test_protected_endpoints_reject_unauthenticated_requests():
    app = create_app(init_infra=False)

    async def _dummy_db():
        yield None

    app.dependency_overrides[get_db_session] = _dummy_db
    client = TestClient(app)

    protected = [
        ("GET", "/v1/me/profile"),
        ("GET", "/v1/me/inventory"),
        ("GET", "/v1/me/rewards"),
        ("GET", "/v1/me/loadouts"),
        ("GET", "/v1/me/loadouts/current"),
        ("GET", "/v1/leaderboards/me"),
        ("POST", "/v1/weapons/smg/unlock"),
        ("POST", "/v1/iap/verify"),
    ]
    for method, path in protected:
        res = client.request(method, path)
        assert res.status_code == 401, f"{method} {path} returned {res.status_code}"
        body = res.json()
        assert body["code"] == "unauthorized"
        assert "traceback" not in res.text.lower()
