import os
import socket
import sys


def main() -> int:
    host = os.environ.get("UDP_SMOKE_HOST", "127.0.0.1")
    port = int(os.environ.get("UDP_SMOKE_PORT", "7777"))
    payload = b"lightwars-udp-smoke"

    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.settimeout(3.0)
    try:
        sock.sendto(payload, (host, port))
        data, _ = sock.recvfrom(1500)
        if data != payload:
            print(f"FAIL: expected {payload!r}, got {data!r}", file=sys.stderr)
            return 1
        print(f"OK: echoed {len(data)} bytes from {host}:{port}")
        return 0
    finally:
        sock.close()


if __name__ == "__main__":
    raise SystemExit(main())
