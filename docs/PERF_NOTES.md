# Light Wars AR — Performance Budget & Profiler Notes (60 FPS = 16.6 ms)

| Subsystem | ProfilerMarker(s) | Target Budget (ms) | Notes / Mitigations |
| :--- | :--- | :--- | :--- |
| **AR / Camera & Depth** | `LightWars.Camera.Acquire`, `Convert`, `Depth.Sample`, `Occlusion.Setup` | **<= 3.0 ms** | `ARDepthProvider` amortizes CPU depth readback to `<= 15 Hz`; `AROcclusionController` binds GPU texture once per frame. |
| **Solo Gameplay (8 Drones)** | `LightWars.DroneAI.Tick`, `WaveDirector.Update`, `LightWars.HitResolve` | **<= 1.5 ms** | Pure-C# state machines, preallocated `RaycastHit[16]` buffer, `Physics.SyncTransforms()` called only on shot frames. |
| **Blaster, Bolts & VFX** | `LightWars.FireController.Tick`, `BoltSystem.Update`, `BoltSystem.Render`, `Decals.Update`, `Blob.Update` | **<= 1.5 ms** | Preallocated struct pools, `Graphics.RenderMeshInstanced`, shared state materials (no per-instance `MaterialPropertyBlock` breaking instancing on drones). |
| **URP Mobile Rendering** | GPU / Render Thread | **<= 8.0 ms** | No real-time shadows, no per-pixel point lights, 3-level LOD on drones, bloom + single color grade, quality tier caps (High 8 / Med 5 / Low 3 drones). |
| **HUD & Audio/Haptics** | `LightWars.Hud.Update`, `Audio.Play`, `Haptics.Play` | **<= 0.5 ms** | Zero-alloc `EventBus` struct events, pooled `AudioSource`s, cached `AndroidJavaObject`s. |
| **Headroom** | — | **2.1 ms** | Thermal & OS margin. |
