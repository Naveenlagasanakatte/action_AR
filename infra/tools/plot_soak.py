"""Plot Light Wars AR soak telemetry CSV to PNG with governor level change annotations."""
from __future__ import annotations

import argparse
import csv
import pathlib
from typing import List


def plot_soak_csv(csv_path: pathlib.Path, out_png: pathlib.Path) -> None:
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    times: List[float] = []
    fps: List[float] = []
    temp: List[float] = []
    batt: List[float] = []
    levels: List[int] = []

    with csv_path.open("r", encoding="utf-8") as f:
        lines = [ln for ln in f if not ln.startswith("#")]
    reader = csv.DictReader(lines)
    for row in reader:
        times.append(float(row["time_s"]))
        fps.append(float(row["fps"]))
        temp.append(float(row["batt_temp_c"]) if row["batt_temp_c"] != "NaN" else 0.0)
        batt.append(float(row["batt_pct"]))
        levels.append(int(row["gov_level"]))

    fig, axes = plt.subplots(3, 1, figsize=(10, 8), sharex=True)
    axes[0].plot(times, fps, label="FPS")
    axes[0].set_ylabel("FPS")
    axes[0].grid(True, alpha=0.3)

    axes[1].plot(times, temp, color="tab:red", label="Temp C")
    axes[1].plot(times, batt, color="tab:green", label="Battery %")
    axes[1].set_ylabel("Temp / Batt")
    axes[1].legend(loc="upper right")
    axes[1].grid(True, alpha=0.3)

    axes[2].step(times, levels, where="post", color="tab:purple", label="Gov Level")
    axes[2].set_ylabel("Level")
    axes[2].set_xlabel("Time (s)")
    axes[2].grid(True, alpha=0.3)

    for i in range(1, len(levels)):
        if levels[i] != levels[i - 1]:
            axes[2].annotate(f"L{levels[i]}", (times[i], levels[i]), fontsize=8)

    fig.suptitle("Light Wars AR — Soak Telemetry")
    fig.tight_layout()
    fig.savefig(out_png, dpi=120)
    plt.close(fig)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("csv_path", type=pathlib.Path)
    parser.add_argument("--out", type=pathlib.Path, required=True)
    args = parser.parse_args()
    plot_soak_csv(args.csv_path, args.out)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
