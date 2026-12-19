# Light Wars AR — Backend API Contract (`/v1`)

## 1. Error Envelope (RFC 7807 `application/problem+json`)
Every failure (including `422` validation errors) returns:
```json
{
  "type": "https://lightwars.example.com/errors/<code>",
  "title": "Human-readable summary",
  "status": 409,
  "detail": "Specific non-sensitive message",
  "code": "refresh_in_flight",
  "request_id": "uuid"
}
```
Stable `ErrorCode` values: `validation_error`, `unauthorized`, `token_expired`, `token_reuse_detected`, `refresh_in_flight`, `forbidden`, `not_found`, `room_not_found`, `room_full`, `room_not_joinable`, `already_in_room`, `identity_in_use`, `not_implemented`, `not_configured`, `rate_limited`, `payload_too_large`, `code_space_exhausted`, `internal_error`.

## 2. Auth & Token Rotation Flow
```mermaid
sequenceDiagram
    participant C as Unity Client
    participant A as FastAPI (/v1/auth)
    C->>A: POST /v1/auth/guest {platform, app_version}
    A-->>C: {access_token (15m JWT), refresh_token (30d opaque), expires_in}
    C->>A: POST /v1/auth/refresh {refresh_token}
    alt Normal rotation
        A-->>C: New {access_token, refresh_token}
    else Duplicate within 10s grace window
        A-->>C: 409 refresh_in_flight
    else Reuse after 10s grace window
        A-->>C: 401 token_reuse_detected (entire family revoked)
    end
```

## 3. Room State Machine
```mermaid
stateDiagram-v2
    [*] --> lobby : POST /v1/rooms
    lobby --> lobby : join / leave / ready
    lobby --> starting : POST /v1/rooms/{code}/start (host, >=2, all ready)
    starting --> [*] : POST /internal/matches/{id}/result or TTL expiry
```

## 4. Phase 9 Unity Client Rules
- Store `refresh_token` in **iOS Keychain** / **Android Keystore-backed encrypted storage** (never `PlayerPrefs`).
- Never judge access-token expiry from the phone's wall clock; use `expires_in` from `/v1/auth/*` and `server_time` from `GET /v1/config`.
- Handle `401` by refreshing once; handle `409 refresh_in_flight` by backing off; handle `429` by honoring `Retry-After`.
- Room `match_server` always returns a **public** address from `MATCH_SERVER_PUBLIC_ADDRS` (never a Docker-internal hostname).

## 5. Quick `curl` Walkthrough
```bash
curl -s http://localhost:8000/v1/config
curl -s -X POST http://localhost:8000/v1/auth/guest -H "Content-Type: application/json" -d '{"platform":"android","app_version":"0.1.0"}'
```
