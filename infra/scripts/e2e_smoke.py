"""End-to-end smoke test against a running docker-compose stack."""
from __future__ import annotations

import hashlib
import hmac
import json
import os
import time
import urllib.request


BASE = os.environ.get("BACKEND_URL", "http://127.0.0.1:8000")
SERVICE_ID = "match-server"
SERVICE_SECRET = os.environ.get("MATCH_HMAC_SECRET", "dev-hmac-secret-change-in-prod")


def req(method: str, path: str, body: dict | None = None, token: str | None = None, extra_headers: dict | None = None) -> dict:
    data = json.dumps(body).encode("utf-8") if body is not None else None
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    if extra_headers:
        headers.update(extra_headers)
    r = urllib.request.Request(f"{BASE}{path}", data=data, headers=headers, method=method)
    with urllib.request.urlopen(r, timeout=5) as resp:
        return json.loads(resp.read().decode("utf-8"))


def main() -> int:
    a = req("POST", "/v1/auth/guest", {"platform": "android", "app_version": "0.1.0", "display_name": "SmokeA"})
    b = req("POST", "/v1/auth/guest", {"platform": "ios", "app_version": "0.1.0", "display_name": "SmokeB"})
    tok_a, tok_b = a["access_token"], b["access_token"]
    uid_a, uid_b = a["user"]["id"], b["user"]["id"]

    room = req("POST", "/v1/rooms", {"mode": "ffa", "network_mode": "cloud", "capacity": 4}, token=tok_a)
    code = room["code"]
    norm_code = f"{code[:3].lower()}-{code[3:].lower()}"
    req("POST", f"/v1/rooms/{norm_code}/join", {}, token=tok_b)
    req("POST", f"/v1/rooms/{code}/ready", {"ready": True}, token=tok_a)
    req("POST", f"/v1/rooms/{code}/ready", {"ready": True}, token=tok_b)

    started = req("POST", f"/v1/rooms/{code}/start", {}, token=tok_a)
    match_id = started["match_id"]
    req("GET", f"/v1/rooms/{code}/ticket", token=tok_a)
    req("GET", f"/v1/rooms/{code}/ticket", token=tok_b)

    now = int(time.time())
    result_body = {
        "started_at": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime(now - 90)),
        "ended_at": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime(now)),
        "winner_team": None,
        "players": [
            {"user_id": uid_a, "team_id": "none", "kills": 5, "deaths": 1, "shots_fired": 20, "shots_hit": 10, "flagged": False},
            {"user_id": uid_b, "team_id": "none", "kills": 1, "deaths": 5, "shots_fired": 15, "shots_hit": 3, "flagged": False},
        ],
    }
    raw = json.dumps(result_body).encode("utf-8")
    ts = str(now)
    sig = hmac.new(SERVICE_SECRET.encode("utf-8"), f"{ts}.".encode("utf-8") + raw, hashlib.sha256).hexdigest()
    hdrs = {"X-Service-Id": SERVICE_ID, "X-Timestamp": ts, "X-Signature": sig}

    res1 = req("POST", f"/internal/matches/{match_id}/result", result_body, extra_headers=hdrs)
    assert res1["idempotent_replay"] is False
    prog = req("GET", "/v1/me/progression", token=tok_a)
    assert prog["xp"] > 0

    res2 = req("POST", f"/internal/matches/{match_id}/result", result_body, extra_headers=hdrs)
    assert res2["idempotent_replay"] is True
    prog2 = req("GET", "/v1/me/progression", token=tok_a)
    assert prog2["xp"] == prog["xp"], "Replay must not double-grant XP"
    print(f"e2e_smoke OK: match_id={match_id}, xp_a={prog2['xp']}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
