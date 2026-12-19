"""Concurrent create/join loadcheck (initial local target: p95 < 150 ms)."""
from __future__ import annotations

import asyncio
import os
import statistics
import time

import httpx

BASE = os.environ.get("BACKEND_URL", "http://127.0.0.1:8000")


async def one_flow(client: httpx.AsyncClient, idx: int) -> tuple[float, bool]:
    t0 = time.perf_counter()
    try:
        r = await client.post("/v1/auth/guest", json={"platform": "android", "app_version": "0.1.0"})
        if r.status_code != 200:
            return (time.perf_counter() - t0) * 1000.0, False
        tok = r.json()["access_token"]
        r2 = await client.post(
            "/v1/rooms",
            json={"mode": "ffa", "network_mode": "cloud", "capacity": 4},
            headers={"Authorization": f"Bearer {tok}"},
        )
        return (time.perf_counter() - t0) * 1000.0, r2.status_code == 200
    except Exception:
        return (time.perf_counter() - t0) * 1000.0, False


async def main() -> int:
    async with httpx.AsyncClient(base_url=BASE, timeout=10.0) as client:
        results = await asyncio.gather(*(one_flow(client, i) for i in range(200)))
    latencies = sorted(r[0] for r in results)
    errors = sum(1 for _, ok in results if not ok)
    p50 = statistics.median(latencies)
    p95 = latencies[int(0.95 * (len(latencies) - 1))]
    p99 = latencies[int(0.99 * (len(latencies) - 1))]
    print(f"200 concurrent flows: p50={p50:.1f}ms p95={p95:.1f}ms p99={p99:.1f}ms errors={errors}")
    return 0 if errors == 0 else 1


if __name__ == "__main__":
    raise SystemExit(asyncio.run(main()))
