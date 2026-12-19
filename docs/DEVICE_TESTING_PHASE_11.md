# Phase 11 — Manual Device Testing (Android & iOS)

## Android Device Checklist
- [ ] **First Launch**: Splash -> 8-stage Onboarding -> Camera permission explainer -> Home Hub.
- [ ] **Navigation & Hub**: All buttons (Solo, FFA, Teams, Loadout, Inventory, Leaderboard, Profile, Shop, Settings) open real screens.
- [ ] **Safety Gate & Runtime Guard**: Safety Gate blocks match start until toggled; covering lens triggers Low-Light / Tracking-Lost warning; backgrounding pauses and requires Resume.
- [ ] **Accessibility & Responsiveness**: Left-handed mirror, `TextScale = 1.40x`, `HighContrast`, `HapticsEnabled = false`, notch/cutout safe area respected.

## iOS Device Checklist
- [ ] **First Launch & Permissions**: `NSCameraUsageDescription` prompt appears only after onboarding explainer; denial offers Settings route.
- [ ] **Navigation, HUD & Pause**: Solo pause freezes local sim (`Time.timeScale = 0`); Multiplayer pause warns server stays live.
- [ ] **Safe Area & Dynamic Island / Home Indicator**: No clipped text or controls under 48 dp.

## 5-Player Usability Test Log (Not Yet Executed)
| Tester | Tasks Completed | Confusing Screens | Navigation / Accessibility Issues | Safety Comprehension | Feedback |
| :--- | :--- | :--- | :--- | :--- | :--- |
| P1–P5 | *Pending physical-device session* | — | — | — | — |
