"""End-to-end match test: creates guests, room, fetches EdDSA tickets, handshakes UDP match-server."""
from __future__ import annotations

import json
import os
import socket
import struct
import time
import urllib.request

API = os.environ.get("BACKEND_URL", "http://127.0.0.1:8000")
UDP_HOST = os.environ.get("UDP_SMOKE_HOST", "127.0.0.1")
UDP_PORT = int(os.environ.get("UDP_SMOKE_PORT", "7777"))


def req(method: str, path: str, body: dict | None = None, token: str | None = None) -> dict:
    data = json.dumps(body).encode("utf-8") if body is not None else None
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    r = urllib.request.Request(f"{API}{path}", data=data, headers=headers, method=method)
    with urllib.request.urlopen(r, timeout=5) as resp:
        return json.loads(resp.read().decode("utf-8"))


def udp_handshake(ticket: str) -> int:
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.settimeout(3.0)
    try:
        # 1. Hello (>= 512 bytes)
        hello = struct.pack("<HBBBQHHIH", 0x4C57, 1, 1, 0, 0, 1, 0, 0, 500) + b"\x00" * 500
        sock.sendto(hello, (UDP_HOST, UDP_PORT))
        chal, _ = sock.recvfrom(1200)
        cookie = chal[23:55]

        # 2. Join {cookie, u16 len + ticket}
        tb = ticket.encode("utf-8")
        payload = cookie + struct.pack("<H", len(tb)) + tb
        join = struct.pack("<HBBBQHHIH", 0x4C57, 1, 3, 1, 0, 2, 0, 0, len(payload)) + payload
        sock.sendto(join, (UDP_HOST, UDP_PORT))
        wel, _ = sock.recvfrom(1200)
        sid = struct.unpack("<Q", wel[23:31])[0]
        return sid
    finally:
        sock.close()


def main() -> int:
    a = req("POST", "/v1/auth/guest", {"platform": "android", "app_version": "0.1.0", "display_name": "E2E_A"})
    b = req("POST", "/v1/auth/guest", {"platform": "ios", "app_version": "0.1.0", "display_name": "E2E_B"})
    ta, tb = a["access_token"], b["access_token"]

    room = req("POST", "/v1/rooms", {"mode": "ffa", "network_mode": "cloud", "capacity": 4}, token=ta)
    code = room["code"]
    req("POST", f"/v1/rooms/{code}/join", {}, token=tb)
    req("POST", f"/v1/rooms/{code}/ready", {"ready": True}, token=ta)
    req("POST", f"/v1/rooms/{code}/ready", {"ready": True}, token=tb)
    req("POST", f"/v1/rooms/{code}/start", {}, token=ta)

    t1 = req("GET", f"/v1/rooms/{code}/ticket", token=ta)["ticket"]
    t2 = req("GET", f"/v1/rooms/{code}/ticket", token=tb)["ticket"]
    sid1 = udp_handshake(t1)
    sid2 = udp_handshake(t2)
    print(f"e2e_match OK: sid1={sid1}, sid2={sid2}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
