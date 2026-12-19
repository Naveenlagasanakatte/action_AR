# Phase 08 — Match Server (Go)

## 1. Implemented Components
- **Compact Binary UDP Protocol** (`match-server/internal/protocol/packet.go`):
  - 16-byte versioned header (`Version=1`, `MsgType`, `Flags`, `Sequence`, `Ack`, `AckBits`).
  - Messages: `Join`, `JoinAck`, `PlayerState`, `ShotClaim`, `DamageEvent`, `Respawn`, `MatchState`.
  - Strict bounds checking on all reads (`packet_test.go` includes `FuzzDecodePacket`).
- **EdDSA Match Ticket Verifier** (`match-server/internal/auth/ticket.go`):
  - Pure stdlib `crypto/ed25519` JWT verification (`alg=EdDSA`, `iss=lightwars-api`, `aud=lightwars-match`, `exp`).
  - Tested directly against Phase 7's `/docs/test-vectors/match_ticket.json` in `ticket_test.go`.
- **Authoritative 20 Hz Room & Anti-Cheat** (`match-server/internal/room/room.go`):
  - Goroutine-per-room isolation with fixed 20 Hz (`50 ms`) `time.Ticker`.
  - Server-owned weapon state (ammo, reload, fire-rate cooldowns, friendly-fire rules, 2 s spawn protection, 3 s respawn, shield-first damage).
  - Rejection rules (`room_test.go` table-driven): `fire_rate`, `ammo_or_reload`, `friendly_fire`, `target_dead_or_protected`, `timestamp_out_of_window` (`[-250ms .. +50ms]` lag window), `out_of_range` (`> 30 m` lag-compensated), `low_confidence`, `implausible_headshot_streak` (`>= 5`), plus per-player `TrustScore` & `Accuracy()`.
- **Backend Result Reporter** (`match-server/internal/reporter/backend.go`):
  - Signs `POST /internal/matches/{match_id}/result` with HMAC-SHA256 (`X-Service-Id`, `X-Timestamp`, `X-Signature`).
- **UDP Server & 100-Room x 4-Bot Load Test**:
  - `match-server/cmd/match-server/main.go` and `match-server/cmd/loadtest/main.go`.

## 2. Verification Commands (Go 1.22+ Host / CI)
`go` is not installed on `PATH` in this CLI environment. Run in `/match-server`:
```bash
gofmt -l .
go vet ./...
go test -race -v ./...
go test -fuzz=FuzzDecodePacket -fuzztime=10s ./internal/protocol
go run ./cmd/loadtest -rooms=100 -bots=4 -duration=10s
```

## 3. Manual Checklist
- [ ] Run `go test -race -v ./...` in `/match-server` and confirm all protocol, ticket vector, and table-driven rejection tests pass.
- [ ] Run `go run ./cmd/loadtest -rooms=100 -bots=4 -duration=30s` and verify `p99` tick duration is well under `50 ms` (`20 Hz`).
- [ ] Start `docker compose up --build`, connect two test clients with valid EdDSA tickets, and confirm `DamageEvent` broadcasts and HMAC-signed result posting to `backend-api` succeed.
