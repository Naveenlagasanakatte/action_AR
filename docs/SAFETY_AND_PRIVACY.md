# Light Wars AR — Safety & Privacy

## 1. Pre-Match Safety Gate (`SafetyGateScreen`)
- Mandatory before entering `InGameHud` (`NavigationService` enforces `IsSafetyAcknowledged`).
- Warns against roads, traffic, stairs, balconies, fragile objects, running while aiming, and playing while driving/cycling. Does **not** claim software can guarantee physical environment safety.

## 2. Runtime Safety Guard (`RuntimeSafetyGuard`)
- Monitors `ARSessionGateStateChangedEvent` (tracking loss, camera permission denial), `LowLightEvent`/`LightRestoredEvent`, `HeatCriticalEvent`, camera interruptions, and `OnApplicationPause`.
- Locks local firing (`MatchLockChangedEvent(true)`) and shows actionable recovery prompts until safe conditions & user intent are confirmed.

## 3. Privacy & Data Handling (Verified Against Codebase)
- `CameraFrameProvider.cs` acquires downscaled `320x320`/`416x416` `XRCpuImage` into an on-device `FrameRingBuffer` for `SentisPersonDetector`. **Raw camera frames are never uploaded.**
- Multiplayer transmits only compact numeric claims (`ShotClaim`), quantized `PlayerState` poses, auth tokens, and match stats.
- Account deletion is exposed via `DELETE /v1/me` (anonymizes profile, revokes tokens). Privacy policy URL is configurable in `PrivacyExplainerScreen`.
