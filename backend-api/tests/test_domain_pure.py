from collections import Counter
from datetime import UTC, datetime, timedelta

import jwt
import pytest

from app.domain.codes import CODE_ALPHABET, generate_room_code, normalize_room_code
from app.domain.display_name import DenylistContentFilter, validate_display_name
from app.domain.progression import (
    MAX_LEVEL,
    compute_progression,
    derive_unlocked_weapons,
    xp_for_level,
)
from app.domain.scoring import compute_pvp_xp, compute_solo_xp
from app.domain.tokens import AccessTokenService, MatchTicketService


def test_room_codes_alphabet_normalization_and_100k_uniformity():
    for bad in ("0", "O", "1", "I", "L"):
        assert bad not in CODE_ALPHABET
    assert len(CODE_ALPHABET) == 31

    assert normalize_room_code(" k9x-4p2 ") == "K9X4P2"
    with pytest.raises(ValueError):
        normalize_room_code("0O1IL2")

    counts = Counter()
    seen = set()
    for _ in range(100_000):
        c = generate_room_code()
        assert len(c) == 6
        seen.add(c)
        counts.update(c)
    assert len(seen) >= 99_990
    expected = (100_000 * 6) / 31
    chi2 = sum(((counts[ch] - expected) ** 2) / expected for ch in CODE_ALPHABET)
    assert chi2 < 80.0


def test_progression_boundaries_cap_and_unlocks():
    assert xp_for_level(1) == 0
    assert xp_for_level(2) == 100
    assert compute_progression(99).level == 1
    assert compute_progression(100).level == 2
    assert compute_progression(101).level == 2
    assert compute_progression(999_999).level == MAX_LEVEL

    unlocked = derive_unlocked_weapons(2, [("pistol", 1), ("smg", 2), ("rocket", 5)])
    assert unlocked == ["pistol", "smg"]


def test_scoring_pvp_and_solo_plausibility():
    assert compute_pvp_xp(5, True, 20, 10, 120, flagged=False) == 50 + 50 + 100 + 25
    assert compute_pvp_xp(5, True, 20, 10, 120, flagged=True) == 0
    assert compute_pvp_xp(5, True, 20, 10, 45, flagged=False) == 0

    assert compute_solo_xp(5, 20, 50, 25, 180) == 200
    with pytest.raises(ValueError):
        compute_solo_xp(1, 5, 10, 15, 60)  # shots_hit > shots_fired


def test_display_name_validation_rejects_unicode_tricks():
    assert validate_display_name("  Light   Warrior_1 ") == "Light Warrior_1"
    for bad in ("ab", "a" * 25, "bad\u200bname", "bad\u202ename", "bad\x00name", "AdminUser"):
        with pytest.raises(ValueError):
            validate_display_name(bad, DenylistContentFilter())


def test_access_jwt_and_match_ticket_security():
    now = datetime.now(UTC)
    svc = AccessTokenService(
        ["secret-key-at-least-32-bytes-long!!"],
        "k1",
        "lightwars-api",
        "lightwars-client",
        900,
    )
    tok = svc.issue("user-1", now)
    claims = svc.decode(tok, now)
    assert claims["sub"] == "user-1"

    # Expired
    with pytest.raises(jwt.ExpiredSignatureError):
        svc.decode(tok, now + timedelta(minutes=20))

    # alg=none rejected
    none_tok = jwt.encode(
        {"sub": "user-1", "iss": "lightwars-api", "aud": "lightwars-client", "typ": "access"},
        "",
        algorithm="none",
    )
    with pytest.raises(jwt.InvalidTokenError):
        svc.decode(none_tok, now)

    # EdDSA match ticket + JWKS (including Phase 8 additive claims)
    tickets = MatchTicketService()
    mt = tickets.issue(
        "u1",
        "m1",
        "K9X4P2",
        "blue",
        "Player-1",
        now,
        mode="teams",
        cap=6,
        players=4,
        lo=["pistol", "smg"],
    )
    verified = tickets.verify(mt)
    assert verified["aud"] == "lightwars-match"
    assert verified["mode"] == "teams"
    assert verified["cap"] == 6
    assert verified["players"] == 4
    assert verified["lo"] == ["pistol", "smg"]
    assert tickets.jwks()["keys"][0]["alg"] == "EdDSA"
