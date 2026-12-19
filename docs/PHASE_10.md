# Phase 10 — Progression, Loadouts, Economy & In-App Purchases

## Implemented Features
- **FastAPI Backend**:
  - Alembic migration `0003_progression_economy_iap.py` (`player_inventory`, `player_rewards`, `purchase_transactions`, `player_entitlements`, `leaderboard_scores`, plus additive columns on `users`, `matches`, `weapon_catalog`).
  - `EconomyService`, `LeaderboardService`, `IapService`, deterministic MVP (`domain/mvp.py`), and endpoints under `/v1/me/*`, `/v1/weapons/{id}/unlock`, `/v1/leaderboards/*`, `/v1/iap/*`.
- **Go Match Server**:
  - Additive `MsgTacticalUse = 19` and `MsgTacticalEvent = 20` in `internal/proto/codec.go` and authoritative `HandleTacticalUse` in `internal/sim/sim.go`.
- **Unity Client**:
  - `EconomyContracts.cs`, `EconomyEvents.cs`, `EconomyApiClient.cs`, `TacticalItemDefinition.cs`, `TacticalItemController.cs`, `IapService.cs`, and UI screens (`ProfileScreen`, `LoadoutScreen`, `LeaderboardScreen`, `ShopScreen`, `PostMatchSummaryScreen`).

## Verification Results
- `pytest backend-api/tests/ -v`: **17 passed, 1 skipped** (6 new Phase 10 tests in `test_phase10_economy_iap.py` + all 11 existing Phase 7 tests; 1 skipped is Docker Postgres/Redis integration placeholder).
- Unity `.asmdef` DAG check: **19 assemblies, acyclic (`DAG acyclic: True`)**.
- **Not executed locally**: `alembic upgrade head` (no Docker/Postgres in local CLI), `go test -race ./...` (no `go` binary on `PATH`), and Unity EditMode Test Runner (no Unity Editor installed).

## Manual Device & External Checklist
- [ ] Run `docker compose up -d` and `alembic upgrade head` against PostgreSQL 16; verify `0003_progression_economy_iap` applies cleanly and downgrades cleanly.
- [ ] Run `go test -race ./...` inside `/match-server` to verify `MsgTacticalUse`/`MsgTacticalEvent` and `HandleTacticalUse`.
- [ ] Open `/unity-client` in Unity 6 (`6000.0.32f1`): zero compile errors; `LightWars.Net.Tests` passes in EditMode.
- [ ] Add `com.unity.purchasing` and configure Apple App Store Connect / Google Play Console sandbox credentials before testing live store receipts.
- [ ] On physical devices: verify Profile XP bar, Weapon Unlock, Loadout Save, Tactical cooldowns in Solo & PvP, Global/Daily/Weekly Leaderboards, and Post-Match MVP/Reward summary.
