# Phase 03 — Blaster and HUD

> **Scope**: Data-driven weapons, deterministic `FireController`, blaster viewmodel (URP Overlay Camera), cosmetic instanced `BoltSystem`, ambient-scaled `MuzzleFlashController`, layered `WeaponAudioPlayer`, iOS/Android/Editor haptics, uGUI+TMP HUD, and `WeaponRange` sandbox scene. No hit detection, drones, damage, networking, or ML yet.

## 1. Key Architectural Decisions
- **UI Framework**: **uGUI + TextMeshPro** (`Screen Space - Overlay` for chrome, `World Space` for blaster-mounted `DiegeticAmmoDisplay`).
- **Viewmodel Rendering**: **URP Overlay Camera Stack** (`Viewmodel` layer with Depth Clear) so the blaster never clips into or disappears behind real walls when walking right up to them.
- **New Editor Assembly**: `LightWars.Combat.Editor` added for `WeaponCatalogExporter`, `ProceduralAudioGenerator`, and `WeaponRangeSceneCreator`. `LightWars.UI` remains isolated (references only `LightWars.Core` + `Unity.InputSystem`).

## 2. Editor Setup (Run Once in Unity 6)
1. **LightWars > Export Weapon Catalog** — writes `/infra/seed/weapon_catalog.json` from `WeaponDefinition` assets (already seeded with `pistol`, `smg`, `rocket`).
2. **LightWars > Generate Procedural Audio** — generates original CC0 WAVs in `Assets/Audio/Generated/`.
3. **LightWars > Create Weapon Range Scene** — generates `Assets/Scenes/WeaponRange.unity` for non-AR testing.

## 3. Zero-Allocation Fire Path Evidence
- `FireController.Tick`: uses preallocated `EventBus` channels (`Publish(in ShotFiredEvent)`), value-type structs (`ShotFiredEvent`, `AmmoChangedEvent`, `SpreadChangedEvent`), and `ITimeSource` with zero heap allocations.
- `BoltSystem`: preallocated `BoltData[]`, `Matrix4x4[]`, and `Vector4[]` arrays rendered via `Graphics.RenderMeshInstanced` (no `TrailRenderer`, no real-time lights).
- Instrumented with `ProfilerMarker`s: `LightWars.FireController.Tick`, `LightWars.BoltSystem.Update`, `LightWars.BoltSystem.Render`, `LightWars.Hud.Update`, `LightWars.Haptics.Play`, `LightWars.Audio.Play`.

## 4. Verification Results
- **Unity EditMode Tests**: Not executed here (Unity Editor not on `PATH`). Run headless with:
  ```bash
  Unity -batchmode -runTests -testPlatform EditMode -projectPath unity-client -testResults results.xml
  ```
- **Static Checks (Observed)**:
  ```text
  Asmdefs: ['LightWars.AR', 'LightWars.AR.Editor', 'LightWars.Combat', 'LightWars.Combat.Editor', 'LightWars.Core', 'LightWars.Meta', 'LightWars.Net', 'LightWars.UI', 'LightWars.Vision']
  Weapons: ['pistol', 'smg', 'rocket']
  1080x2400 coverage=0.1376 (13.76%), 720x1280 coverage=0.1376 (13.76%)
  ```

## 5. Manual Device Checklist (Pass / Fail Criteria)
- [ ] **Fire latency**: Record screen + audio in slow-motion video; flash, sound, and haptic start within **1 frame (~16 ms)** of trigger pull; note any device with higher audio output latency.
- [ ] **Distinct haptics**: `pistol` (sharp tap), `smg` (rapid light pulses), `rocket` (heavy thump + tail) are distinguishable blindfolded; zero vibration when haptics disabled; iOS `CHHapticEngine` recovers after backgrounding and phone call.
- [ ] **Android fallback**: Test one device without `hasAmplitudeControl()` and one on API 24–25 if available.
- [ ] **Fire rates**: SMG holds **750 rpm ±5%** across a 30-round mag; pistol cannot be fired faster than **250 ms** by mashing.
- [ ] **Reload**: Radial arc matches `reloadMs`; empty mag + Fire = dry-fire click, no shot.
- [ ] **HUD**: Every button reachable with one thumb on a 6.7" phone; Fire hold + movement works simultaneously; zero notch/home-indicator overlap; chrome `<= 20%` of screen (`13.76%`).
- [ ] **Gyro lag**: Blaster trails fast turns and settles in `< 300 ms`; zero drift while standing still for 60 s.
- [ ] **Realism Check — Viewmodel**: Walk right up to a wall; blaster does not clip into or disappear behind it.
- [ ] **Realism Check — Bolts**: Bolt is visible in flight (not instant), converges on crosshair, and glow is visible in direct sunlight AND a dark room.
- [ ] **Realism Check — Muzzle flash**: Stronger in dim room, subtle outdoors, never blinding (`<= 100 ms`).
- [ ] **Realism Check — Audio**: 3 consecutive shots sound distinct (pitch + layer variation); 3D sound pans as you rotate near a target.
- [ ] **Performance**: Holds **60 FPS** firing SMG for 30 s with HUD up; Low tier visibly lighter with no FPS drop or GC spikes.
