# Phase 06 — Performance and Thermal

> **Scope**: `QualityGovernorCore` (Solo & PvP ladders, hysteresis, thermal floors, anti-flap backoff, refresh-rate divisor steps), native iOS/Android thermal & battery bridges (`LightWars.Platform`), `ScalableBufferManager` discrete render-scale applier, `PerfMarkers` (16 stages), `[HotPath]` allocation scanner, `PoolRegistry`, `SoakBot` + `SoakTelemetryCsv`, and `/infra/tools/` plotting/comparison scripts.

## 1. Architectural Decisions
- **Render Scale**: `ScalableBufferManager.ResizeBuffers` at discrete ladder steps (`1.00`, `0.85`, `0.70`) with discrete URP `renderScale` fallback only when Dynamic Resolution is unsupported (`Screen Space - Overlay` HUD stays at native resolution).
- **AR Camera Config**: Selected only at session start (e.g., 30 fps for Battery Saver) so tracking is never restarted mid-match.
- **New Assembly**: `LightWars.Platform` (references `LightWars.Core` only) isolates `LightWarsThermal.mm`, `LightWarsThermalBridge.java`, `ThermalNormalization`, `ThermalSimulator`, and `BatterySaverService`.

## 2. Platform APIs to Double-Check on Device / Xcode / Android Studio
- **iOS (`LightWarsThermal.mm`)**: `NSProcessInfo.processInfo.thermalState` (`Nominal=0..Critical=3`), `NSProcessInfoThermalStateDidChangeNotification`, `isLowPowerModeEnabled`.
- **Android (`LightWarsThermalBridge.java`)**: `PowerManager.addThermalStatusListener` (API 29+), `PowerManager.getThermalHeadroom(10)` (API 30+, returns `NaN` when unsupported), `ACTION_BATTERY_CHANGED` (`EXTRA_TEMPERATURE` in tenths of °C), and API 24–28 battery temperature fallback.
- **Unity 6 (`6000.0.32f1`)**: `FrameTimingManager.IsFeatureEnabled()` (enable Frame Timing Stats in Player Settings), `ScalableBufferManager.ResizeBuffers`, Android **Optimized Frame Pacing** enabled in Player Settings (`vSyncCount = 0`).

## 3. Observed Test & Tool Output
### Python Tools (`pytest` in `/infra/tools`)
```text
test_alloc_scan.py::test_alloc_scan_flags_bad_hotpath_and_passes_clean PASSED [ 50%]
test_plot_soak.py::test_plot_soak_generates_png_from_synthetic_csv PASSED [100%]
============================== 2 passed in 0.64s ==============================
```

### `[HotPath]` Allocation Scanner (`alloc_scan.py`)
```text
python infra/tools/alloc_scan.py unity-client/Assets/Scripts
alloc_scan: 0 finding(s)
```

### Unity Asmdef Check
```text
Asmdefs: ['LightWars.AR', 'LightWars.AR.Editor', 'LightWars.Combat', 'LightWars.Combat.Editor', 'LightWars.Core', 'LightWars.Meta', 'LightWars.Net', 'LightWars.Platform', 'LightWars.UI', 'LightWars.Vision', 'LightWars.Vision.Editor']
DAG & perf-tools.yml OK
```

### Unity EditMode & PlayMode Tests
Unity 6 Editor and `shellcheck` are not on `PATH` in this CLI environment. Run headless with:
```bash
Unity -batchmode -runTests -testPlatform EditMode -projectPath unity-client -testResults results_editmode.xml
Unity -batchmode -runTests -testPlatform PlayMode -projectPath unity-client -testResults results_playmode.xml
shellcheck infra/tools/android_soak_capture.sh
```

## 4. Manual Device Checklist (Pass / Fail Criteria)
- [ ] **Devices**: Mid-range Android (Snapdragon 6/7-series, 4–6 GB RAM, ARCore depth) + iPhone (A13–A15) + optional 120 Hz device. Save CSVs/plots to `/docs/soak-results/`.
- [ ] **Pass A (Normal 20 min)**: Median `FPS >= 55` in first 10 min; `<= 2` ladder changes per 5 min after minute 5; no `Severe+` thermal; memory growth `<= 5%`; `0 B` steady-state GC; battery drain recorded.
- [ ] **Pass B (Forced Heat)**: Governor steps down in Solo ladder order; HUD toast appears at most once per 5 min; Critical warning banner appears before any crash/freeze.
- [ ] **Pass C (Battery Saver)**: Measurably lower battery drain than A; playable; debug overlay shows plane-mesh occlusion fallback.
- [ ] **Recovery**: Rest 3 min after forced step-down -> steps up **one level at a time**, no oscillation.
- [ ] **Refresh Rate**: 60 Hz panel uses `60 -> 30` (never `45`); 90/120 Hz uses `60 -> 45/40 -> 30`.
- [ ] **PvP Ladder**: ML stays `>= 10 Hz` until emergency level; hit rate at 10 Hz vs 15 Hz unchanged within scaled staleness limits.
- [ ] **Realism Check — Low Tier**: Effects visibly lighter (shorter bolt trails, smaller flash) yet drones, telegraphs, bolts, and chair occlusion remain clearly readable and dodgeable.
- [ ] **Realism Check — Resolution**: At `0.70` scale, real camera view acceptable, HUD text stays crisp (native resolution), and step transitions do not hitch.
- [ ] **Startup & Lifecycle**: First muzzle flash/explosion/decal show zero hitch (shader warm-up); 30 s backgrounding / phone call do not cause false step-downs.
- [ ] **Trace Comparison**: Compare Xcode Instruments & Android Perfetto captures against `lightwars_soak.csv`; note any clock/temperature mismatches.
