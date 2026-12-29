import json
import pathlib
from typing import Any

from app.config import Settings
from app.main import create_app

REPO_ROOT = pathlib.Path(__file__).resolve().parents[2]
OPENAPI_PATH = REPO_ROOT / "docs" / "openapi.json"

PHASE_10_ROUTES = frozenset(
    {
        "/v1/iap/products",
        "/v1/iap/restore",
        "/v1/iap/verify",
        "/v1/leaderboards/daily",
        "/v1/leaderboards/global",
        "/v1/leaderboards/me",
        "/v1/leaderboards/weekly",
        "/v1/me/inventory",
        "/v1/me/loadouts",
        "/v1/me/loadouts/current",
        "/v1/me/profile",
        "/v1/me/rewards",
        "/v1/me/rewards/claim",
        "/v1/weapons/{weapon_id}/unlock",
    }
)

# Prometheus scrape endpoint is intentionally excluded from the public API schema.
EXCLUDED_APP_ROUTES = frozenset({"/metrics"})


def _load_live_and_committed() -> tuple[dict[str, Any], dict[str, Any]]:
    app = create_app(Settings(app_env="development"), init_infra=False)
    live: dict[str, Any] = app.openapi()
    committed: dict[str, Any] = json.loads(OPENAPI_PATH.read_text(encoding="utf-8"))
    return live, committed


def test_openapi_json_structure_is_valid() -> None:
    assert OPENAPI_PATH.is_file(), f"Missing OpenAPI spec at {OPENAPI_PATH}"
    spec: Any = json.loads(OPENAPI_PATH.read_text(encoding="utf-8"))
    assert isinstance(spec, dict)
    assert isinstance(spec.get("openapi"), str) and spec["openapi"].startswith("3.")
    assert isinstance(spec.get("info"), dict)
    assert spec["info"].get("title") == "Light Wars AR Backend API"
    assert isinstance(spec["info"].get("version"), str)
    assert isinstance(spec.get("paths"), dict) and len(spec["paths"]) > 0
    assert isinstance(spec.get("components"), dict)
    assert isinstance(spec["components"].get("schemas"), dict)


def test_openapi_matches_live_fastapi_app() -> None:
    live, committed = _load_live_and_committed()

    if live == committed:
        return

    live_paths = set(live.get("paths", {}))
    committed_paths = set(committed.get("paths", {}))
    missing_paths = sorted(live_paths - committed_paths)
    extra_paths = sorted(committed_paths - live_paths)
    changed_paths = sorted(
        p for p in (live_paths & committed_paths) if live["paths"][p] != committed["paths"][p]
    )

    live_schemas = set(live.get("components", {}).get("schemas", {}))
    committed_schemas = set(committed.get("components", {}).get("schemas", {}))
    missing_schemas = sorted(live_schemas - committed_schemas)
    extra_schemas = sorted(committed_schemas - live_schemas)
    changed_schemas = sorted(
        s
        for s in (live_schemas & committed_schemas)
        if live["components"]["schemas"][s] != committed["components"]["schemas"][s]
    )

    details = [
        "Committed docs/openapi.json drifts from the live FastAPI app.",
        "Regenerate with: cd backend-api && python scripts/export_openapi.py",
    ]
    if missing_paths:
        details.append(f"Missing paths: {missing_paths}")
    if extra_paths:
        details.append(f"Extra paths: {extra_paths}")
    if changed_paths:
        details.append(f"Changed paths: {changed_paths}")
    if missing_schemas:
        details.append(f"Missing schemas: {missing_schemas}")
    if extra_schemas:
        details.append(f"Extra schemas: {extra_schemas}")
    if changed_schemas:
        details.append(f"Changed schemas: {changed_schemas}")
    raise AssertionError("\n".join(details))


def test_phase_10_routes_are_documented() -> None:
    live, committed = _load_live_and_committed()
    missing_live = sorted(PHASE_10_ROUTES - set(live["paths"]))
    missing_committed = sorted(PHASE_10_ROUTES - set(committed["paths"]))
    assert not missing_live, f"Phase 10 routes missing from live app: {missing_live}"
    assert not missing_committed, (
        f"Phase 10 routes missing from docs/openapi.json: {missing_committed}"
    )


def test_excluded_routes_are_explicit_and_absent_from_schema() -> None:
    app = create_app(Settings(app_env="development"), init_infra=False)
    excluded: set[str] = set()
    for route in app.routes:
        orig_router = getattr(route, "original_router", None)
        if orig_router is None:
            continue
        for inner in orig_router.routes:
            if not getattr(inner, "include_in_schema", True):
                excluded.add(getattr(inner, "path", ""))

    assert excluded == EXCLUDED_APP_ROUTES, (
        f"Unexpected include_in_schema=False routes: {sorted(excluded)} "
        f"(expected {sorted(EXCLUDED_APP_ROUTES)})"
    )

    committed = json.loads(OPENAPI_PATH.read_text(encoding="utf-8"))
    for path in EXCLUDED_APP_ROUTES:
        assert path not in committed["paths"], f"Excluded route {path} should not be in OpenAPI"
