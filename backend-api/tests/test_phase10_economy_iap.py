from datetime import UTC, datetime

from fastapi.testclient import TestClient

from app.domain.economy import compute_match_coins, level_up_coin_bonus, list_all_iap_products
from app.domain.leaderboard import compute_leaderboard_points, daily_period_key, weekly_period_key
from app.domain.mvp import MvpCandidate, select_mvp
from app.domain.progression import compute_progression, xp_for_level
from app.main import create_app
from app.services.iap_service import SandboxReceiptVerifier


def test_progression_curve_and_level_ups():
    assert xp_for_level(1) == 0
    assert xp_for_level(2) == 100
    assert xp_for_level(3) == 300
    p = compute_progression(150)
    assert p.level == 2
    assert p.xp_into_level == 50
    assert p.xp_for_next == 200


def test_mvp_selection_is_deterministic_with_ties():
    c1 = MvpCandidate(
        user_id="b",
        kills=5,
        deaths=2,
        assists=1,
        shots_fired=20,
        shots_hit=10,
        won=True,
    )
    c2 = MvpCandidate(
        user_id="a",
        kills=5,
        deaths=2,
        assists=1,
        shots_fired=20,
        shots_hit=10,
        won=True,
    )
    c3 = MvpCandidate(
        user_id="c",
        kills=20,
        deaths=0,
        assists=0,
        shots_fired=20,
        shots_hit=20,
        won=True,
        flagged=True,
    )
    assert select_mvp([c1, c2, c3]) == "a"


def test_economy_and_leaderboard_formulas():
    assert compute_match_coins(won=True, kills=10, is_mvp=True) == 20 + 30 + 30 + 25
    assert level_up_coin_bonus(4) == 90

    now = datetime(2026, 5, 14, 18, 0, tzinfo=UTC)
    assert daily_period_key(now) == "lb:daily:20260514"
    assert weekly_period_key(now) == "lb:weekly:202620"
    assert compute_leaderboard_points(
        kills=4,
        won=True,
        shots_fired=10,
        shots_hit=5,
        flagged=False,
    ) == 400 + 500 + 50
    assert compute_leaderboard_points(
        kills=10,
        won=True,
        shots_fired=10,
        shots_hit=10,
        flagged=True,
    ) == 0


def test_iap_products_are_cosmetic_only():
    products = list_all_iap_products()
    assert len(products) >= 2
    assert all(p.is_cosmetic_only for p in products)


def test_sandbox_receipt_verifier_states():
    import asyncio

    v = SandboxReceiptVerifier()
    g = asyncio.run(v.verify("sandbox", "com.lightwars.skin.solar_flare", "tx1", "OK"))
    r = asyncio.run(v.verify("sandbox", "com.lightwars.skin.solar_flare", "tx2", "REJECT_BAD"))
    rf = asyncio.run(v.verify("sandbox", "com.lightwars.skin.solar_flare", "tx3", "REFUND_1"))
    p = asyncio.run(v.verify("sandbox", "com.lightwars.skin.solar_flare", "tx4", "PENDING_1"))
    assert g.valid and g.status == "granted"
    assert not r.valid and r.status == "rejected"
    assert not rf.valid and rf.status == "refunded"
    assert not p.valid and p.status == "pending"


def test_iap_products_endpoint():
    app = create_app(init_infra=False)
    client = TestClient(app)
    res = client.get("/v1/iap/products")
    assert res.status_code == 200
    body = res.json()
    assert "products" in body
    assert all(p["is_cosmetic_only"] is True for p in body["products"])
