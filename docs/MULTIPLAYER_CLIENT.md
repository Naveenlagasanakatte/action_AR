# Light Wars AR — Multiplayer Client Architecture

## 1. Assembly Boundaries
- `LightWars.Core` defines `INetworkTransport`, `ITokenStore`, `ISharedAnchorProvider`, `IRemotePlayerPoseSource`, `ILobbyGateway`, and all multiplayer struct events (`MultiplayerEvents.cs`).
- `LightWars.Net` references **only** `LightWars.Core`.
- `LightWars.UI` and `LightWars.Meta` reference **only** `LightWars.Core` (+ `Unity.InputSystem` in `UI`) and communicate with `LightWars.Net` strictly via `ILobbyGateway` and `EventBus`.

## 2. FastAPI Control Plane Integration (`HttpApiClient`)
- Endpoints: `GET /v1/config`, `POST /v1/auth/guest`, `POST /v1/auth/refresh`, `POST /v1/rooms`, `POST /v1/rooms/{code}/join`, `GET /v1/rooms/{code}`, `POST /v1/rooms/{code}/ready`, `POST /v1/rooms/{code}/leave`, `POST /v1/rooms/{code}/start`, `GET /v1/rooms/{code}/qr`, `GET /v1/rooms/{code}/ticket`.
- Refresh tokens are persisted via `ITokenStore` (`SecureTokenStore`: iOS Keychain P/Invoke / Android Keystore bridge; never `PlayerPrefs`).
- Handles `401` with single-flight token refresh, `409 refresh_in_flight` with backoff, `429` with `Retry-After`, and RFC 7807 `application/problem+json` error envelopes.

## 3. Go Match Server UDP Integration (`NetworkConnectionManager`)
- Implements the exact Phase 8 `v1` 23-byte Little-Endian header (`magic=0x4C57`, `version=1`, `<=1200 B`).
- Handshake: `Hello (>=512 B) -> Challenge (32 B cookie) -> Join {cookie, ticket} -> Welcome {sessionId, slot, team, weaponTableHash}`.
- Reliability: Gaffer 16-bit sequence + 32-bit `ackBits`, bounded 64-entry reliable queue, `RTO = max(100 ms, 2 * sRTT)`, max 8 retries.
- Combat Authority: `MultiplayerShotSink` sends a reliable `ShotClaim` on **every** trigger pull (including misses `targetId=0`). Local muzzle flash/audio/haptic remain purely optimistic until `ShotAck` / `DamageEvent` arrives.
