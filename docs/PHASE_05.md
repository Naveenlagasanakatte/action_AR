# Phase 05 — Vision Hit Engine

> **Scope**: Non-visual on-device person detection pipeline (`Sentis 2.1.2` + `NullPersonDetector` + `FakePersonDetector`), coordinate/monotonic-clock mappers, greedy IoU `DetectionTracker`, latency-compensated fire-time `HitEvaluator` (`VisionShotSink`), `ModelLicenseGate`, `StageLatencyRecorder`, debug overlay, and Editor test harness. No networking, player-ID attribution, team colors, or server validation yet.
> **Note on Constants**: All thresholds, ranges, and budgets in `VisionSettings` and `HitEvalConfig` are **initial targets** and are configurable at runtime/in `ScriptableObject`s.

## 1. Sentis `2.1.2` (`Unity.Sentis`) Version-Sensitive APIs
- `ModelLoader.Load(ModelAsset)`
- `new Worker(Model, BackendType.GPUCompute | BackendType.CPU)`
- `worker.ScheduleIterable(Tensor<float>)` (stepped per frame up to `inferenceBudgetMsPerFrame`, default `3.0 ms`)
- `worker.PeekOutput() as Tensor<float>` + `ReadbackRequest()` / `IsReadbackRequestDone()` / `DownloadToArray()`
- `Tensor<float>.Upload(float[])` (reused NCHW input tensor, zero per-frame allocation)
- `ModelQuantizer.QuantizeWeights(QuantizationType.Float16, model)` (documented in `MODEL_SELECTION.md`)

## 2. Range Table (`h = f_px * 1.7 / d`, assuming ~65° vertical FOV -> `f_320 ≈ 251 px`, `f_416 ≈ 326 px`)
| Distance `d` (m) | Height @ 320px (`h_320`) | Height @ 416px (`h_416`) | Notes |
| :---: | :---: | :---: | :--- |
| 2 m | 213 px | 277 px | Reliable |
| 4 m | 107 px | 139 px | Reliable |
| 6 m | 71 px | 92 px | Reliable |
| 8 m | 53 px | 69 px | Reliable |
| 10 m | 43 px | 55 px | Reliable |
| 12 m | **35.5 px** | 46 px | `320px` approaches 35 px floor |
| 15 m | *28.4 px* (<35 px) | **36.9 px** | `416px` approaches 35 px floor (`maxEffectiveRangeM` initial target) |
| 20 m | *21.3 px* (<35 px) | *27.7 px* (<35 px) | Below 35 px detector floor |

## 3. Confidence Formula
`Confidence = clamp01( detectorScore * keypointFactor * depthConsistency * sizeConsistency * stalenessFactor * flatSurfacePenalty )`
- `sizeConsistency = 0.65` if `|depthDist - sizeDist| / depthDist > 0.35` (defends against posters/miniatures).
- `flatSurfacePenalty = 0.60` if box median depth matches surrounding ring within `0.10 m`.
- `depthConsistency = 0.80` when depth is unavailable, `0.88` beyond `depthReliableMaxM` (`5 m`).
- `stalenessFactor` decays linearly up to `25%` across `[0 .. maxDetectionAgeMs (150 ms)]`.

## 4. Zero-Allocation Fire Path Evidence
- `VisionShotSink.ResolveAtFire` reuses a preallocated `DetectionSet` (`PersonDetection[10]`) and calls `HitEvaluator.Evaluate` using only stack-allocated structs (`HitResult`, `Rect`, `Vector2`, `Pose`).
- `HitEvaluatorTests.Evaluate_ZeroManagedAllocationAfterWarmup` asserts `GC.GetAllocatedBytesForCurrentThread()` delta == `0` across 100 evaluations.

## 5. Verification Results
- **Unity EditMode Tests**: Not executed here (Unity 6 Editor not on `PATH`). Run headless with:
  ```bash
  Unity -batchmode -runTests -testPlatform EditMode -projectPath unity-client -testResults results.xml
  ```
- **Static Checks (Observed)**:
  ```text
  Asmdefs: ['LightWars.AR', 'LightWars.AR.Editor', 'LightWars.Combat', 'LightWars.Combat.Editor', 'LightWars.Core', 'LightWars.Meta', 'LightWars.Net', 'LightWars.UI', 'LightWars.Vision', 'LightWars.Vision.Editor']
  Vision isolation & export_to_onnx.py syntax OK
  (No .onnx/.tflite/.sentis files tracked in git)
  ```

## 6. Manual Device Checklist (Pass / Fail Targets)
- [ ] **Stage Latency Table**: Record p50/p95 on mid-range Android & iPhone (`Preprocess`, `Schedule`, `InferenceWall`, `Readback`, `Postprocess`, `FrameToResult`, `AgeAtFire`, `Resolve`). Targets: `FrameToResult <= 60 ms` p95; `AgeAtFire <= 100 ms` p95; main thread `<= 2 ms/frame`; `FPS >= 55` at `15 Hz` (measured `12–15 Hz`).
- [ ] **Detection Accuracy (2 consenting adults only)**: Stand at 2, 4, 6, 8, 10, 12, 15 m (standing/walking/crouching/side/back, indoor/outdoor, bright/dim, 20 shots/cell). Targets: recall `>= 95%` at `<= 8 m` well-lit, `>= 80%` at `8–15 m`; head precision `>= 70%` with keypoints.
- [ ] **Distance Limits**: Measure farthest reliable distance at `320` and `416` input; tune `maxEffectiveRangeM` and verify `depthReliableMaxM` on LiDAR vs ARCore Depth.
- [ ] **False Positives (5 min walk, no player)**: Posters, mannequins, TV, statues, glass reflections, coats on hanger, backpacks, shadows, pets. Target: **0 confirmed hits**; log flat-surface & size penalty triggers.
- [ ] **Wall Blocking**: Behind wall corner, glass door, half-height partition -> reports `BlockedByGeometry`; stepping out clears it.
- [ ] **Latency Compensation**: Pan `~60 deg/s` + strafe target; hit rate with compensation ON > OFF.
- [ ] **Low Light & Tracking Loss**: Low light -> `Degraded` + Phase 2 banner, no crash. Cover lens -> `Unavailable`, 0 hits, recovers when uncovered.
- [ ] **Thermal & Privacy**: 10 min at 15 Hz (record FPS/temp/drain); network monitor confirms 0 frames/keypoints leave device and 0 frames written in release builds.
- [ ] **Realism Check**: Debug zones align with real person during slow panning with no perceptible lag; hit marker fires in same frame as shot.
