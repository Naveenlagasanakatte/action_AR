# Light Wars AR — Multiplayer Load Test Report

## 1. Test Tooling
- Go load generator: `match-server/cmd/loadtest` (simulates concurrent rooms, 4-player FFA & 6-player Teams, `PlayerState`, `ShotClaim`, `DamageEvent`, reconnects).
- Target budget: `100` concurrent rooms x `4` players (`400` active sessions) holding `20 Hz` (`50 ms` tick) with zero `lightwars_skipped_ticks_total`.

## 2. Execution Status
- **Simulated Bot Load Test**: **Not yet executed locally** (`go` compiler/runtime is not installed on this Windows CLI `PATH`). Run in CI or Docker with:
  ```bash
  go run ./cmd/loadtest -addr 127.0.0.1:7777 -rooms 100 -players 4 -duration 60s
  ```
- **Physical Device Multiplayer Test**: **Not yet executed** (requires >= 2 physical phones + live server).
- *Honesty Note*: Simulated Go bot traffic validates server CPU/tick capacity only and does not prove real mobile Wi-Fi/cellular performance.
