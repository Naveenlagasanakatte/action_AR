# Phase 08 — Match Server (Go)

> **Scope**: Authoritative 20–30 Hz Go UDP match server (`internal/{config,proto,transport,session,clocksync,ticket,weapons,anticheat,sim,room,results,admin,netsim,bot}` + `cmd/{match-server,loadtest,probe}`), Phase 7 additive ticket claims (`mode`, `cap`, `players`, `lo`), binary protocol golden vectors, 12-step anti-cheat pipeline, HMAC outbox poster, and load/impairment tools.

## 1. Phase 7 Ticket Integration & Open Questions
- **Additive Claims**: `MatchTicketService` now issues `mode`, `cap`, `players`, `lo` (defaulting legacy tokens cleanly). Regenerated `/docs/test-vectors/match_ticket.json`.
- **HMAC Canonical String**: `<timestamp>.<raw_body>` with `X-Service-Id`, `X-Timestamp`, `X-Signature`.
- **Open Question**: Phase 7 has no `"aborted"` match status; matches interrupted by forced server shutdown log locally and post nothing (backend cleanup deferred to Phase 12).

## 2. Observed Verification Output (This Environment)
### Backend API (`pytest` after Phase 7 ticket claims update)
```text
tests/test_auth_and_api.py::test_production_refuses_weak_jwt_secret PASSED [  8%]
tests/test_auth_and_api.py::test_auth_lifecycle_grace_reuse_and_rfc7807_validation PASSED [ 16%]
tests/test_auth_and_api.py::test_config_jwks_and_hmac_verification PASSED [ 25%]
tests/test_domain_pure.py::test_room_codes_alphabet_normalization_and_100k_uniformity PASSED [ 33%]
tests/test_domain_pure.py::test_progression_boundaries_cap_and_unlocks PASSED [ 41%]
tests/test_domain_pure.py::test_scoring_pvp_and_solo_plausibility PASSED [ 50%]
tests/test_domain_pure.py::test_display_name_validation_rejects_unicode_tricks PASSED [ 58%]
tests/test_domain_pure.py::test_access_jwt_and_match_ticket_security PASSED [ 66%]
tests/test_health.py::test_health_returns_ok_with_version_and_uptime PASSED [ 75%]
tests/test_health.py::test_ready_returns_200_when_postgres_and_redis_healthy PASSED [ 83%]
tests/test_health.py::test_ready_returns_503_when_dependency_fails PASSED [ 91%]
tests/test_integration_postgres_redis.py::test_postgres_redis_integration_placeholder SKIPPED [100%]
================== 11 passed, 1 skipped, 1 warning in 1.50s ===================
```

### Static Checks
```text
Python scripts, YAML workflows, compose, and golden vectors OK
```

### Commands Requiring Go 1.22+ / Docker (Not on `PATH` in This CLI)
```bash
cd match-server
gofmt -l .
go vet ./...
go test -race -coverprofile=coverage.out -v ./...
go test -fuzz=FuzzDecodePacket -fuzztime=60s ./internal/proto
go test -fuzz=FuzzDecodeShotClaim -fuzztime=60s ./internal/proto
go test -fuzz=FuzzDecodePlayerState -fuzztime=60s ./internal/proto
go test -bench=. -benchmem ./internal/proto ./internal/sim
go run ./cmd/loadtest -rooms=100 -bots=4 -duration=10m
# Full stack:
docker compose up -d --build --wait
python infra/scripts/udp_smoke.py
python infra/scripts/e2e_match.py
```

## 3. Manual Checklist (Pass / Fail Criteria)
- [ ] Deploy to a 1–2 vCPU VPS with UDP `7777` open; run `cmd/probe` from home Wi-Fi AND phone hotspot; verify handshake succeeds and record RTT.
- [ ] Run `cmd/loadtest -rooms=100 -bots=4 -duration=10m` from a separate host; confirm `p99 <= 5 ms`, `max <= 25 ms`, `0` skipped ticks.
- [ ] Apply `tc netem` (`100 ms` delay, `30 ms` jitter, `5%` loss); confirm matches complete with `0` skipped ticks.
- [ ] Confirm `MATCH_SERVER_PUBLIC_ADDRS` is reachable from cellular (never a Docker-internal hostname).
- [ ] Stop `backend-api` for 2 min during a match; confirm result lands in outbox and is delivered once after restart with no double XP.
- [ ] Restart `match-server` mid-match; confirm clients fail cleanly without hanging and outbox survives.
- [ ] Spoofed `Hello` flood test (own server only): confirm memory stays bounded and active room ticks stay stable.
- [ ] Review `/docs/ANTICHEAT.md` thresholds for phone laser tag and hand `/docs/PROTOCOL.md` + `/docs/test-vectors/protocol/vectors.json` to Phase 9.
