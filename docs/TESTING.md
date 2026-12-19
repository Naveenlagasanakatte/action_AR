# Light Wars AR — Testing Index

## Unity EditMode Suites (`unity-client/Assets/Tests/EditMode/`)
- `LightWars.Core.Tests`: `ServiceLocatorTests`, `EventBusTests`
- `LightWars.AR.Tests`: `ARSessionGateTests`, `DownscalerTests`, `FrameRingBufferTests`, `IosPlistPostProcessorTests`, `LightMonitorTests`
- `LightWars.Combat.Tests`: `FireControllerTests`, `WeaponAndBoltTests`, `HudAndCompassTests`, `HapticsAndAudioTests`
- `LightWars.Solo.Tests`: `SpawnPlannerTests`, `DroneStateMachineTests`, `WaveDirectorTests`, `BossWardenTests`, `HitResolutionTests`, `PlayerVitalsAndScoringTests`
- `LightWars.Vision.Tests`: `CoordinateAndLatencyTests`, `PostprocessorAndTrackerTests`, `HitEvaluatorTests`, `VisionPipelineAndGateTests`
- `LightWars.Perf.Tests`: `GovernorCoreTests`, `ThermalAndRefreshTests`
- `LightWars.Net.Tests`: `NetworkSerializerTests`, `SequencerAndAckTests`, `SessionReconnectAndSyncTests`, `TargetAttributorAndAuthTests`, `Phase10EconomyAndLoadoutTests`, `TacticalProtocolTests` (see [NETWORK_TESTING.md](file:///d:/my%20code/mygame/docs/NETWORK_TESTING.md))
- `LightWars.UI.Tests`: `NavigationAndOnboardingTests`, `SettingsAndAccessibilityTests`, `SafetyGuardAndLocalizationTests` (see [PHASE_11.md](file:///d:/my%20code/mygame/docs/PHASE_11.md))

## Backend & Match Server
- FastAPI (`/backend-api`): `pytest` (includes `test_phase10_economy_iap.py`, `test_phase12_security_metrics.py`)
- Go Match Server (`/match-server`): `go test -race ./...` and `go test -fuzz=FuzzDecodePacket ./internal/proto`
- Repository & Release Audit: `python infra/tools/release_audit.py`
