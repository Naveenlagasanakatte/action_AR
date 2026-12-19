# Light Wars AR — 20-Minute Thermal & Soak Test Protocol

## 1. Fixed Environmental & Device Preconditions
- Start battery `>= 90%`, initial battery temperature `< 30 °C`.
- Protective case **removed**.
- Screen brightness fixed at **50%**; media volume at **50%**.
- Ambient room temperature **22–25 °C**, device **not charging**, Wi-Fi ON, background apps closed.

## 2. Test Scenarios (20 Minutes Each)
1. **Scenario A (Normal Solo Bot Run)**: `SoakSandbox` / `SoakAR` with `SoakBot` + `WaveDirector` (8 drones, boss every 5 waves), `SoakLoadBurners` **OFF**, Governor **ON**.
2. **Scenario B (Worst-Case Forced Heat)**: Same as A, with `SoakLoadBurners` (`enableCpuBurner` / `enableGpuBurner` TEST ONLY) enabled to force step-downs and verify ladder order, HUD toast, and Critical banner.
3. **Scenario C (Battery Saver Run)**: Same as A with `BatterySaverService.Enabled = true` (`30 fps`, `VFX Low`, `scale 0.85`, plane-mesh occlusion fallback).

## 3. Capturing & Plotting Results
- **In-App CSV**: Pulled from `Application.persistentDataPath/lightwars_soak.csv` (1 Hz rows).
- **Android (`adb`)**: Run `bash infra/tools/android_soak_capture.sh android_adb.csv com.lightwars.ar`.
- **iPhone (Xcode Instruments)**: Capture **Energy Log**, **Thermal State**, and **Metal System Trace**.
- **Android (Perfetto)**: Capture system trace + GPU counters alongside `android_soak_capture.sh`.
- **Plotting & A/B Compare**:
  ```bash
  python infra/tools/plot_soak.py run_a.csv --out docs/soak-results/run_a.png
  python infra/tools/compare_runs.py run_a.csv run_c.csv
  ```
