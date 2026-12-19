# Light Wars AR — Asset & License Register

All assets must be original, CC0, or explicitly licensed for commercial mobile distribution. No copyrighted characters, weapons, or audio from existing franchises.

| Asset | Source | License | Used In |
| :--- | :--- | :--- | :--- |
| `BlasterPlaceholder_TODO` (`~0.25m` primitive cube) | Original procedural Unity primitive | CC0 / Original | `WeaponRangeSceneCreator` (`BlasterViewmodel`) |
| `Drone_Scout_0.30m_TODO` (`0.30m` primitive sphere) | Original procedural Unity primitive | CC0 / Original | `SoloSceneCreators` / `DroneVisualRig` |
| `Drone_Gunner_0.45m_TODO` / `Heavy_0.60m_TODO` / `Warden_1.20m_TODO` | Original procedural Unity primitives | CC0 / Original | `DroneDefinition` |
| `LaserBoltInstanced.shader` | Original HLSL shader | Project License (Original) | `BoltSystem` |
| `HolographicHud.shader` | Original HLSL shader | Project License (Original) | `HudController` / `DiegeticAmmoDisplay` |
| `DronePBRInstanced.shader` | Original HLSL shader | Project License (Original) | `DroneVisualRig` |
| `PlaneOcclusionFallback.shader` | Original HLSL shader | Project License (Original) | `AROcclusionController` |
| `ShadowCatcher.shader` | Original HLSL shader | Project License (Original) | Blob/contact shadows |
| `ImpactDecal.shader` | Original HLSL shader | Project License (Original) | `ImpactDecalAndExplosionPool` |
| `ExplosionLayer.shader` | Original HLSL shader | Project License (Original) | `ImpactDecalAndExplosionPool` |
| `sfx_shot_*.wav`, `sfx_dry_fire.wav`, `sfx_reload_*.wav` | `ProceduralAudioGenerator.cs` (synthesized) | CC0 / Original | `WeaponAudioPlayer` / `DroneAudioPool` |
| *ML Model Slot (Drop-In)* | See `/docs/MODEL_SELECTION.md` (`YOLOX-Nano` / `NanoDet-Plus-m` / `BlazePose`) | `Apache-2.0` (must pass `ModelLicenseGate`) | `SentisPersonDetector` (no weights committed in Phase 5) |
| *Test Sample Images* | Local consenting-adult or CC0/synthetic only (never committed without license) | CC0 / Consenting | `DetectorTestHarnessWindow` |
