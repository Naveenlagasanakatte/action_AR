"""Send a Phase 8 binary Ping packet to localhost:7777 and verify the Pong reply."""
import os
import socket
import struct
import sys
import time


def main() -> int:
    host = os.environ.get("UDP_SMOKE_HOST", "127.0.0.1")
    port = int(os.environ.get("UDP_SMOKE_PORT", "7777"))

    now_ns = time.monotonic_ns()
    # 23-byte LE header: magic(0x4C57), ver(1), type(6=Ping), flags(0), sessionId(0), seq(1), ack(0), ackBits(0), payloadLen(8)
    hdr = struct.pack("<HBBBQHHIH", 0x4C57, 1, 6, 0, 0, 1, 0, 0, 8)
    pkt = hdr + struct.pack("<Q", now_ns)

    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.settimeout(3.0)
    try:
        sock.sendto(pkt, (host, port))
        data, _ = sock.recvfrom(1200)
        if len(data) < 23 + 12:
            print(f"FAIL: short Pong ({len(data)} bytes)", file=sys.stderr)
            return 1
        magic, ver, mtype, *_ = struct.unpack("<HBBBQHHIH", data[:23])
        if magic != 0x4C57 or ver != 1 or mtype != 7:
            print(f"FAIL: bad Pong header magic={magic:#x} ver={ver} type={mtype}", file=sys.stderr)
            return 1
        print(f"OK: Pong received from {host}:{port} ({len(data)} bytes)")
        return 0
    finally:
        sock.close()


if __name__ == "__main__":
    raise SystemExit(main())
