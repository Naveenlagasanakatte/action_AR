# Light Wars AR — Vision Hit Contract & Coordinate Conventions

## 1. Coordinate Spaces
```text
Camera Sensor (W_src x H_src)        Center-Crop Square (S x S)        Unity Viewport [0..1]x[0..1]
(0,0) top-left                       (0,0) top-left                   (0,1) top-left     (1,1) top-right
  +-----------------------+            +-----------+                    +------------------------+
  |   |               |   |            |           |                    |                        |
  |   |  CropRect     |   |  ------->  |  Model    |  --------------->  |      + (0.5, 0.5)      |
  |   |  (S x S)      |   |  downscale |  Space    |  flipY +         |      reticle           |
  +-----------------------+            +-----------+  crop/orient/      +------------------------+
                                                      mirror            (0,0) bottom-left  (1,0) bottom-right
```

- **Model / Image Space**: `(0, 0)` is **top-left**, `(1, 1)` is **bottom-right** (normalized `[0..1]`).
- **Unity Viewport Space**: `(0, 0)` is **bottom-left**, `(1, 1)` is **top-right**, crosshair reticle at `(0.5, 0.5)`.
- **Center-Crop & Orientation**: `CoordinateMapper` transforms `Model <-> Viewport` accounting for `CapturedFrame.CropRect`, `SourceWidth x SourceHeight`, `ScreenOrientation` (`Portrait`, `PortraitUpsideDown`, `LandscapeLeft`, `LandscapeRight`), and `IsMirrored`.

## 2. Monotonic Clock Convention
- `TimestampMapper` normalizes:
  - **ARCore** (`args.timestampNs`, monotonic nanoseconds since boot) -> monotonic client ns.
  - **ARKit** (`args.timestampNs` / seconds) -> monotonic client ns anchored to `Stopwatch.GetTimestamp()`.
- Never uses wall-clock (`DateTime.UtcNow`) so NTP jumps cannot corrupt `detectionAgeMs` or Phase 8 `ShotClaim.clientTimestamp`.

## 3. `HitResult` to Phase 8 `ShotClaim` Mapping
| `HitResult` Field (Core) | Type | Phase 8 `ShotClaim` Field | Notes |
| :--- | :--- | :--- | :--- |
| `Hit` | `bool` | — | Gates whether hit claim is attached |
| `Zone` | `HitZone` (`Body`, `HeadCore`, `WeakPoint`) | `hitZone` | Server applies authoritative weapon damage × zone multiplier |
| `Confidence` | `float` `[0..1]` | `confidencePct` (`u8`, `0..100`) | Product of detector score, keypoint, depth, size, and staleness factors |
| `Distance` | `float` (meters) | `distanceCm` (`u16`, `cm`) | Phase 8 additive field (derived from depth/range estimator) |
| — | `uint32` | `shotSeq` (`u32`) | Phase 8 additive field (monotonic per-player shot counter; every trigger pull including misses sends a `ShotClaim` with `targetId = 0`) |
| `TimestampNs` | `long` | `clientTimestamp` (`u64` ns) | Monotonic client clock in nanoseconds |
| `LocalTrackId` | `int` | — | Used locally + by Phase 9 `ITargetAttributor` |
| `FrameIndex` | `long` | — | Links to Phase 2 `FrameRingBuffer` for Phase 9 torso color sampling |

## 4. Attribution & Anti-Cheat Note
- `ITargetAttributor.ResolveTargetId(in HitResult)` returns `Unknown` in Phase 5.
- In Phase 9 (PvP), a visual hit **without** an attributed `PlayerID` (via shared AR pose + torso color signature) awards **no PvP credit**—defending against posters, mannequins, TVs, and bystanders.
