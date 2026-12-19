# Light Wars AR — Performance & Thermal Budgets

> **Initial Targets**: Every number below is an initial configurable target to be replaced with measured device data from the Phase 6 soak runs.

## 1. Frame Time Split (60 FPS = `16.6 ms`; 30 FPS = `33.3 ms`)
- **Main Thread Total**: `<= 8.0 ms` (AR/Camera `<= 3.0 ms`, Gameplay + AI + Spawner + HitResolve + Governor `<= 3.0 ms`, HUD `<= 1.0 ms`, Margin `1.0 ms`)
- **Render Thread / GPU**: `<= 8.0 ms`
- **Background Threads**: ML inference, tensor readback, postprocess, and netcode run off the main thread.

## 2. Stage Budget & Measurement Table
| Stage | `PerfMarkers` Name | Owner Phase | Budget @ 60 FPS (ms) | Mid-Range Android (ms) | iPhone A13–A15 (ms) |
| :--- | :--- | :---: | :---: | :---: | :---: |
| AR Frame Acquire | `AR.FrameAcquire` | Phase 2 | `<= 1.5` | *to be measured on device* | *to be measured on device* |
| AR Convert | `AR.Convert` | Phase 2 | `<= 1.5` | *to be measured on device* | *to be measured on device* |
| Vision Preprocess | `Vision.Preprocess` | Phase 5 | `<= 0.5` (bg/main) | *to be measured on device* | *to be measured on device* |
| Vision Inference | `Vision.Inference` | Phase 5 | `<= 3.0` / frame slice | *to be measured on device* | *to be measured on device* |
| Vision Postprocess | `Vision.Postprocess` | Phase 5 | `<= 0.5` | *to be measured on device* | *to be measured on device* |
| Hit Resolve | `Hit.Resolve` | Phase 5 | `<= 0.5` | *to be measured on device* | *to be measured on device* |
| Drone AI | `Combat.DroneAI` | Phase 4 | `<= 1.0` (8 drones) | *to be measured on device* | *to be measured on device* |
| Bolts | `Combat.Bolts` | Phase 3 | `<= 0.5` | *to be measured on device* | *to be measured on device* |
| Net Send / Receive / Apply | `Net.Send`, `Net.Receive`, `Net.Apply` | Phase 9 | `<= 0.5` | *to be measured on device* | *to be measured on device* |
| HUD Update | `Hud.Update` | Phase 3 | `<= 1.0` | *to be measured on device* | *to be measured on device* |
| Audio / Haptics | `Audio.Play`, `Haptics.Play` | Phase 3 | `<= 0.3` | *to be measured on device* | *to be measured on device* |
| Governor Update | `Governor.Update` | Phase 6 | `<= 0.2` | *to be measured on device* | *to be measured on device* |
| VFX Update | `Vfx.Update` | Phase 4 | `<= 0.5` | *to be measured on device* | *to be measured on device* |

## 3. Global Ceilings (Initial Targets)
- **Steady-State GC**: `0 B/frame`
- **Memory Growth**: `<= 5%` over 20 minutes; total ceiling `<= 650 MB` (4 GB devices) / `<= 900 MB` (6 GB+ devices)
- **GPU Draw Budget**: Draw calls `<= 150`, SetPass calls `<= 60`, Visible triangles `<= 150k`
- **Battery Drain**: `<= 35%/h` (Default), `<= 25%/h` (Battery Saver)
- **Thermal Pass**: No `Severe` or higher within 20 min at `22–25 °C` with Governor enabled; `<= 2` ladder changes per 5 min after minute 5.
