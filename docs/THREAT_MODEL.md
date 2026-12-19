# Light Wars AR — Threat Model

- **Assets**: Player accounts & refresh tokens, EdDSA match tickets, Postgres `player_inventory`/`player_entitlements`/`leaderboard_scores`, authoritative Go room state, on-device camera frames.
- **Trust Boundaries**:
  1. **Unity Client <-> FastAPI (`/v1`)**: HTTPS/TLS in staging/production; JWT Bearer (`15m`), rotating SHA-256 refresh tokens (`30d`, reuse detection), RFC 7807 non-disclosing errors, Pydantic `extra="forbid"`.
  2. **Unity Client <-> Go Match Server (`:7777/udp`)**: Stateless `Hello (>=512 B) -> Challenge (32 B HMAC cookie)` anti-amplification handshake, `Join` EdDSA ticket validation, bounded `1200 B` datagrams, rate limits, trust-score anti-cheat.
  3. **Go Match Server -> FastAPI (`/internal/matches/{id}/result`)**: HMAC-SHA256 (`X-Service-Id`, `X-Timestamp`, `X-Signature`) + optional IP allowlist.
- **Key Residual Risks**: On-path UDP spoofing/eavesdropping until DTLS/QUIC is enabled; client-side ML spoofing within server plausibility bounds.
