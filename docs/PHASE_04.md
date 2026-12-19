# Phase 04 — Solo Mode

> **Scope**: Solo Wave Survival with 3 drone types (`Scout`, `Gunner`, `Heavy`), 3-phase `Warden` boss, depth-occluded hit resolution (`SoloShotSink`), `PlayerVitals`, `ScoringSystem`, `RunController`, and Realism Layer (occlusion + plane fallback, lighting match, grounding shadows, camera-feed grain, layered explosions, 3D spatial audio). No person-detection ML, networking, loadouts, or IAP.

## 1. Occlusion Approach & AR Foundation `6.0.4` Caveats
- **Primary**: `AROcclusionController` binds `AROcclusionManager.environmentDepthTexture` globally as `_LightWarsEnvDepthTex` (`_LightWarsUseEnvDepth = 1`). All Solo shaders (`DronePBRInstanced`, `LaserBoltInstanced`, `ShadowCatcher`, `ImpactDecal`, `ExplosionLayer`) include `ARDepthOcclusion.hlsl`. Opaque drones clip with a `0.03 m` bias; transparent FX use a soft-edge fade across `[realDepth - 0.02m .. realDepth + 0.04m]`.
- **Fallback**: When hardware depth is unavailable or `QualityTier == Low`, `_LightWarsUseEnvDepth = 0` and `PlaneOcclusionFallback.shader` (`ColorMask 0`, `ZWrite On`) is enabled on detected `ARPlane` meshes.
- **Viewmodel Exclusion**: `BlasterViewmodel` remains on the `Viewmodel` layer rendered by the URP Overlay Camera (Depth Clear), never occluded by real walls.
- **Depth Debug View**: Toggle via `ARDebugOverlay.ToggleDepthDebugView()`.
- **Version Caveats (`ARFoundation 6.0.4` / `URP 17.0.3`)**: `TryAcquireEnvironmentDepthCpuImage` yields `DepthFloat32` (meters) or `DepthUint16` (millimeters) depending on iOS/Android driver; `ARDepthProvider` handles both formats and amortizes CPU readback to `<= 15 Hz`.

## 2. Drone State Transition Table
| From | Trigger / Condition | To | Notes |
| :--- | :--- | :--- | :--- |
| `Spawning` | `0.4 s` elapsed (invulnerable) | `Patrol` | Scale/emissive fade-in |
| `Patrol` | `1.5 s` elapsed | `Strafe` | Drifts around spawn point |
| `Strafe` | Cooldown ready + `ILineOfSight` + AttackToken acquired (`max 2`) | `TelegraphLaser` | Emissive red pulse + windup tone (`>= 0.5 s`) |
| `TelegraphLaser` | Telegraph timer complete | `Fire` -> `Strafe` | Target locks at telegraph END (no leading), `9 m/s` bolt |
| `Patrol` / `Strafe` | Near-miss (`0.5 m`) or damage taken (cooldown `2.0 s`) | `Evade` | `0.6 s` burst, returns to `Strafe` |
| Any (non-Dead) | `HP <= 0` | `Dying` -> `Dead` | `0.5 s` death spin + explosion |
| *Any active* | `ARSession != Tracking` | *Paused* | All AI timers & firing freeze |

## 3. Wave Curve & Scoring Tables
- **Wave Budget**: `budget(w) = 8 + 5 * w`. Costs: `Scout = 1`, `Gunner = 2` (from wave 2), `Heavy = 4` (from wave 4). `Warden` Boss every 5th wave.
- **Max Alive**: `min(tierCap, 3 + w / 2)` where `tierCap` = High `8` / Med `5` / Low `3`. Intermission `5.0 s`.
- **Floor Fallback Constant**: `SpawnPlanner.DefaultFloorOffsetBelowCameraM = 1.4f` when no horizontal plane exists within `3 m` (after `5 s` hint timeout).
- **Scoring**: `Scout = 100`, `Gunner = 200`, `Heavy = 400`, `WardenBoss = 5000`; `HeadCore = x1.5`, `WeakPoint = x2.0` (damage `x2.5`); 3 s kill combo `+0.1` up to `x3.0`; wave clear `100 * w`; no-damage wave bonus `500`.

## 4. Steady-State Zero-GC Verification
- `SoloShotSink` preallocates `RaycastHit[16]` (`Physics.RaycastNonAlloc` after `Physics.SyncTransforms()`).
- `BoltSystem` uses preallocated `BoltData[]`, `Matrix4x4[]`, `Vector4[]`.
- `EventBus.Publish(in evt)` dispatches value-type structs with 0 heap allocations.

## 5. Verification & Sandbox Scene Instructions
1. In Unity 6 Editor, run **LightWars > Create Solo Sandbox Scene** (`Assets/Scenes/SoloSandbox.unity`) and **LightWars > Create Solo AR Scene** (`Assets/Scenes/SoloAR.unity`).
2. Press Play in `SoloSandbox.unity` with fake providers (`FakePlaneProvider`, `FakeDepthProvider`, `FakeAnchorProvider`) to verify a full `Wave -> Boss -> GameOver` loop.
3. Run EditMode tests headless:
   ```bash
   Unity -batchmode -runTests -testPlatform EditMode -projectPath unity-client -testResults results.xml
   ```
   *(Not executed in this CLI because Unity Editor is not on `PATH`; static asmdef isolation check passed: `UI` and `Meta` do not reference `Net` or `Combat`.)*

## 6. Manual Device Checklist (Pass / Fail Criteria)
- [ ] **Spawn**: 20 consecutive spawns appear `2–6 m` away, never inside a wall/floor/ceiling, never `< 1.5 m`; both scanned planes and 5 s no-plane fallback work.
- [ ] **Realism Check — Occlusion**: Walk behind chair, table, doorway, wall; drones, bolts, and explosions are hidden (`< ~2 cm` halo on LiDAR).
- [ ] **Realism Check — Depth-Blocked Shots**: Shooting a drone behind a real wall deals **0 damage**; stepping out and shooting hits.
- [ ] **Realism Check — Grounding**: Blob shadow sits flush on floor under each drone and fades with height.
- [ ] **Realism Check — Lighting**: Toggle room lights and sunlight vs shade; drone brightness/tint follows within `~1 s` without flicker.
- [ ] **Realism Check — Camera Match**: Virtual drones do not look cleaner/sharper than the camera feed; grain is invisible in bright daylight.
- [ ] **Dodge Test**: Moving `1 m` sideways dodges Gunner shots `~80%` of the time; telegraph noticeable with screen-only and sound-only.
- [ ] **Off-Screen Cue**: Drone telegraphing behind player is locatable by 3D sound within `~1 s` and HUD incoming arrow points to it.
- [ ] **Drift & Tracking Loss**: 10 min in `4x4 m` area with 3 s lens cover -> AI pauses on tracking loss, recovers without visible pop.
- [ ] **Boss**: 3 phases trigger at `66%` / `33%` HP; weak point `x2.5` damage visible; `1.5 s` transition invulnerability clear.
- [ ] **Damage Feedback**: Directional vignette `<= 300 ms`, real world stays visible, low-health heartbeat audible over ducked SFX.
- [ ] **Performance**: **60 FPS** with 8 drones + bolts + explosions on mid-range Android for 5 min; Low tier visibly lighter.
- [ ] **Safety**: Countdown banner shown; run auto-pauses on incoming call / backgrounding.
