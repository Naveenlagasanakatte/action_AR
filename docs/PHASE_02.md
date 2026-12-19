# Phase 02 — AR Core (Data Plumbing)

> **Scope**: AR Foundation data plumbing (permissions, ARSession gate, async downscaled camera frame pipeline, light estimation monitor, and zero-GC debug overlay). No shaders, VFX, ML inference, or gameplay yet.

## 1. Files Created / Updated
### `/unity-client`
- `Assets/Plugins/Android/AndroidManifest.xml` — `CAMERA`, `VIBRATE`, `INTERNET`, `NEARBY_WIFI_DEVICES` (`neverForLocation`), `ACCESS_FINE_LOCATION` (`maxSdkVersion="32"`), `android.hardware.camera.ar` (`required="true"`).
  - **Editor Setting**: In `Project Settings > XR Plug-in Management > ARCore`, set **Requirement = Required**.
- `Assets/Scripts/Core/AREvents.cs` — `ARGateState`, `PermissionState`, `ARSessionGateStateChangedEvent`, `LightEstimateEvent`, `LowLightEvent`, `LightRestoredEvent`.
- `Assets/Scripts/AR/Editor/LightWars.AR.Editor.asmdef`
- `Assets/Scripts/AR/Editor/IosPlistPostProcessor.cs` — Idempotent `IPostprocessBuildWithReport` Info.plist patcher (`NSCameraUsageDescription`, `NSMotionUsageDescription`, `NSLocalNetworkUsageDescription`, `NSBonjourServices` -> `_lightwars._udp`, `NSLocationWhenInUseUsageDescription`).
- `Assets/Scripts/AR/Editor/ARBootstrapSceneCreator.cs` — Menu `"LightWars > Create AR Bootstrap Scene"` generating `Assets/Scenes/ARBootstrap.unity` (`ARSession`, `XROrigin`, `ARCameraManager` with `LightEstimation`, `ARPlaneManager` horizontal+vertical, `AROcclusionManager` `EnvironmentDepthMode.Best`). **Run this menu item once in Unity Editor.**
- `Assets/Scripts/AR/Permissions/CameraPermissionService.cs` — Explicit `CAMERA` permission flow (`PermissionState` + Settings deep-link).
- `Assets/Scripts/AR/Session/DeviceCapabilities.cs` — Registered in `ServiceLocator` (`IsDepthSupported`, `IsLightEstimationSupported`, `IsPlaneDetectionSupported`).
- `Assets/Scripts/AR/Session/ARSessionGate.cs` — `ARSessionGate` state machine behind `IARSessionProvider`.
- `Assets/Scripts/UI/DeviceSupportScreen.cs` — EventBus-driven UI for `ARSessionGate` states (Open Settings, Install ARCore, Unsupported/Solo-disabled note, Retry).
- `Assets/Scripts/AR/Camera/CameraFrameConfig.cs` — `ScriptableObject` (`320`/`416`, `15 Hz` runtime-mutable cap, ring capacity `4`, `RGB24`).
- `Assets/Scripts/AR/Camera/Downscaler.cs` — Pure-C# nearest + bilinear + center-crop-to-square.
- `Assets/Scripts/AR/Camera/FrameRingBuffer.cs` — Preallocated `NativeArray<byte>` slots, single-producer/multi-reader, latest & timestamp lookup, drop-oldest policy.
- `Assets/Scripts/AR/Camera/CapturedFrame.cs` — `CapturedFrame` struct pairing pixel slot with same-frame main-thread `Pose`, `XRCameraIntrinsics`, and `TimestampNs`.
- `Assets/Scripts/AR/Camera/CameraFrameProvider.cs` — `TryAcquireLatestCpuImage` + `ConvertAsync` with strict `Dispose()` on error/pause and `ProfilerMarker`s (`Acquire`, `Convert`, `Downscale`, `RingWrite`).
- `Assets/Scripts/AR/Lighting/LightMonitorConfig.cs` & `LightMonitor.cs` — Cross-platform light estimation (`averageBrightness` on ARCore; `averageIntensityInLumens` log10-normalized fallback on iOS) + hysteretic `LowLightEvent` / `LightRestoredEvent`.
- `Assets/Scripts/AR/Debug/ARDebugOverlay.cs` — Development-only triple-tap overlay with zero-GC `StringBuilder` and reused `Texture2D` thumbnail.
- `Assets/Tests/EditMode/`: `LightWars.AR.Tests.asmdef`, `DownscalerTests.cs`, `FrameRingBufferTests.cs`, `LightMonitorTests.cs`, `ARSessionGateTests.cs`, `IosPlistPostProcessorTests.cs`.

## 2. Zero-Allocation Hot Path Verification
- `CameraFrameProvider.OnCameraFrameReceived` acquires `XRCpuImage` into a stack struct, captures `CapturedFrame` (`readonly struct`), and calls `cpuImage.ConvertAsync` directly into native memory, then `FrameRingBuffer.Write` copies via `NativeArray<byte>.Copy` into preallocated `Allocator.Persistent` slots—zero `new byte[]` or managed heap allocations per frame.
- `FrameRingBufferTests.Write_ZeroManagedAllocationsAfterWarmup` asserts `GC.GetAllocatedBytesForCurrentThread()` delta == `0` across 50 writes.
- `CameraFrameProvider` exposes `AcquireMarker`, `ConvertMarker`, `DownscaleMarker`, and `RingWriteMarker` for Unity Profiler verification.

## 3. AR Foundation `6.0.4` APIs to Double-Check in Unity Editor
- `ARCameraManager.requestedLightEstimation` (`LightEstimation` flags enum in AR Foundation 6.0.4).
- `AROcclusionManager.requestedEnvironmentDepthMode` (`EnvironmentDepthMode.Best`) and `descriptor.environmentDepthImageSupported`.
- `XRCpuImage.ConvertAsync(ConversionParams)` + `AsyncConversion.GetData<byte>()` & `Dispose()`.
- `ARCameraFrameEventArgs.timestampNs` and `ARSession.notTrackingReason`.

## 4. Test Execution Status
Unity Editor is not installed in this CLI environment, so EditMode tests were not executed here. Run them headless with:
```bash
Unity -batchmode -runTests -testPlatform EditMode -projectPath unity-client -testResults results.xml
```
Static checks run locally:
```text
Asmdefs: ['LightWars.AR', 'LightWars.AR.Editor', 'LightWars.Combat', 'LightWars.Core', 'LightWars.Meta', 'LightWars.Net', 'LightWars.UI', 'LightWars.Vision']
AndroidManifest.xml valid XML & asmdef DAG OK
```

## 5. Manual Device Checklist (Pass / Fail Criteria)
- [ ] **Fresh install**: Camera permission prompt appears once; tapping Allow reaches `Tracking` within **5 s**.
- [ ] **Deny camera**: `PermissionDenied` screen appears; tapping **Open Settings** opens OS settings; granting Camera and returning resumes AR without app restart.
- [ ] **Unsupported / NeedsInstall**: Non-AR device shows `Unsupported` (Solo-mode-disabled note) with no crash; outdated ARCore device prompts `NeedsInstall` -> `ARSession.Install()`.
- [ ] **Tracking loss**: Cover lens or shake phone; `Lost` state appears with `notTrackingReason`, then recovers to `Tracking` when uncovered with no crash.
- [ ] **Low light (Android & iOS)**: Cover lens partly; `LowLight` fires **once** (no flicker); uncover and confirm `LightRestored` fires once. Verify on both ARCore (`averageBrightness`) and ARKit (`averageIntensityInLumens`).
- [ ] **Frame pipeline performance**: Debug overlay shows **~15 Hz** captures; `Acquire + Convert` `< 3.0 ms` on main thread; rendering holds **60 FPS** with overlay on; `Drops = 0` at idle.
- [ ] **10-minute soak test**: Zero memory growth in Unity Profiler; zero `XRCpuImage` dispose warnings in `logcat` / Xcode console.
- [ ] **Depth flags**: LiDAR iPhone Pro and depth-capable Android report `IsDepthSupported = true`; non-depth device reports `false` and runs normally.
- [ ] **Realism Check — Plane Grounding**: Point at a floor with plane detection on; confirm horizontal planes appear within **~3 s** (base for Phase 4 shadow grounding).
