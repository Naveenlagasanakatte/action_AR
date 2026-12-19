# Light Wars AR — Match Ticket Contract (EdDSA / Ed25519)

## 1. Overview
Match servers verify players **statelessly** using an Ed25519 public key fetched from `GET /.well-known/jwks.json` (or configured PEM), without sharing the API's HS256 signing secret.

## 2. JWT Header & Claims
- **Algorithm**: `EdDSA` (Ed25519) with `kid` header.
- **Claims**:
  - `iss`: `"lightwars-api"`
  - `aud`: `"lightwars-match"`
  - `sub`: `user_id` (UUID)
  - `mid`: `match_id` (UUID)
  - `room`: 6-char normalized room code
  - `team`: `"none" | "blue" | "red"`
  - `name`: sanitized `display_name`
  - `mode`: `"ffa" | "teams"` (Phase 8 additive)
  - `cap`: room capacity `2..6` (Phase 8 additive)
  - `players`: player count at match start (Phase 8 additive)
  - `lo`: array of up to 3 weapon IDs in player's loadout (Phase 8 additive)
  - `jti`, `iat`, `exp` (`<= 300 s` TTL)

## 3. Phase 8 (Go) Test Vector
See `/docs/test-vectors/match_ticket.json` for a generated Ed25519 public key (`PEM` and raw base64url `x`), sample `EdDSA` JWT, and expected claims for Go unit tests.
