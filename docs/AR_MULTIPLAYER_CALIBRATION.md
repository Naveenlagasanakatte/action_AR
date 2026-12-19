# Light Wars AR — Multiplayer Spatial Calibration & Target Attribution

## 1. Shared-Anchor Reality & Abstraction
Independent ARCore / ARKit sessions initialize their world origins at each device's local startup pose. Identical `(x, y, z)` coordinates on two phones do **not** represent the same physical point in the room.

- `ISharedAnchorProvider` (`LightWars.Core`) abstracts shared origin acquisition (`WorldToShared` / `SharedToWorld`) and drift monitoring.
- `SharedAnchorCalibrationController` (`LightWars.AR`) validates AR readiness, camera permission, and tracking state before calibration.
- `HostOriginFallbackProvider` is an **explicitly labelled development fallback** that sets the local origin without cross-device synchronization. Production cross-device alignment requires plugging an `ICloudAnchorBackend` (ARCore Cloud Anchors, ARKit WorldMap sharing, or a physical QR marker anchor).

## 2. Visual Detection to Player Identity (`MultiplayerTargetAttributor`)
- Combines Phase 5 `HitResult` (on-device ML person detection + depth) with `IRemotePlayerPoseSource` transformed through `ISharedAnchorProvider`.
- **Invariants**:
  1. A detected human is never automatically treated as a registered player.
  2. Shirt color is never used as standalone proof of identity.
  3. Ambiguous candidates (within `AmbiguityMarginDeg`) or low-confidence detections return `"Unknown"`, submitting `targetId = 0` rather than assigning arbitrary damage credit.
