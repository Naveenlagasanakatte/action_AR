# Light Wars AR — Engineering & Realism Rules

## Non-Negotiables (Engineering)
- Never read full-resolution camera frames on the main thread. ML input is a downscaled CPU image (`320x320` or `416x416`), acquired asynchronously.
- Target 60 FPS rendering (`16.6 ms` total budget), ML at `12–15 Hz`, server tick `20–30 Hz`.
- The server is authoritative. Never trust client purchase flags or shot claims.
- Hit detection on real humans is visual (on-device ML); shared AR pose and color signature are used only to assign credit to a player ID.
- Keep HUD under `15–20%` of screen area.
- Every phase: write tests where testable, update `/docs/PHASE_NN.md`, and end with a Manual Device Checklist.
- Repo layout: `/unity-client`, `/backend-api` (FastAPI), `/match-server` (Go), `/infra`, `/docs`, `/.github/workflows`. Do not restructure without asking.

## Realism Doctrine
1. **AR Integration**: Depth occlusion (`AROcclusionManager`) with plane-mesh fallback; light estimation driving scene lighting; contact/blob shadows on planes; subtle configurable camera-feed matching (grain, bloom, exposure); real-world meter scale; anchors + pose filtering.
2. **Laser & Combat VFX**: Visible short-travel bolts, HDR core + glow, cheap fake surface light (no real-time shadows), ambient-scaled muzzle flash, pooled decals, layered occluded explosions, Low-tier thermal variants.
3. **Drones & Enemies**: PBR metal/roughness + AO, AI-state emissives, procedural secondary motion, readable windup telegraphs, 3-level LOD + GPU instancing.
4. **Spatial Audio**: 3D audio + distance LPF, environment-aware reverb, directional cues, non-repeating hit-confirm variations, audio ducking, layered weapon SFX.
5. **Weapon & Player Feel**: Gyro lag (`Slerp`), recoil, spread bloom, walking sway, synced haptics, optimistic trigger feedback, damage vignette `<= 300 ms`.
6. **UI Realism**: Diegetic/holographic UI under 15–20% screen area, high contrast in sun and dark rooms.
7. **Performance Budget**: 16.6 ms total (AR/camera 3 ms, gameplay 3 ms, rendering 8 ms, ML/net on background threads); Mobile URP only; `QualityGovernor` + `ProfilerMarker`s.

## Safety & Privacy
- Never fully block the camera view; show boundary/obstacle warnings; safety gate before matches.
- Camera frames are processed on-device only and never uploaded.
