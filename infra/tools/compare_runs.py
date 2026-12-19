"""Compare two soak CSV runs and print an A/B summary table."""
from __future__ import annotations

import argparse
import csv
import pathlib
import statistics


def summarize_csv(path: pathlib.Path) -> dict[str, float]:
    with path.open("r", encoding="utf-8") as f:
        lines = [ln for ln in f if not ln.startswith("#")]
    rows = list(csv.DictReader(lines))
    fps = [float(r["fps"]) for r in rows]
    p95 = [float(r["p95_ms"]) for r in rows]
    batt = [float(r["batt_pct"]) for r in rows]
    return {
        "median_fps": statistics.median(fps) if fps else 0.0,
        "median_p95_ms": statistics.median(p95) if p95 else 0.0,
        "batt_drop_pct": (batt[0] - batt[-1]) if len(batt) >= 2 else 0.0,
    }


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("run_a", type=pathlib.Path)
    parser.add_argument("run_b", type=pathlib.Path)
    args = parser.parse_args()
    a = summarize_csv(args.run_a)
    b = summarize_csv(args.run_b)
    print(f"Metric          | Run A       | Run B")
    print(f"Median FPS      | {a['median_fps']:11.2f} | {b['median_fps']:11.2f}")
    print(f"Median P95 (ms) | {a['median_p95_ms']:11.2f} | {b['median_p95_ms']:11.2f}")
    print(f"Battery Drop %  | {a['batt_drop_pct']:11.2f} | {b['batt_drop_pct']:11.2f}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
