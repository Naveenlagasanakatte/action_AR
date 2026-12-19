# Light Wars AR — Binary UDP Protocol (`v1`)

## 1. Wire Conventions
- **Endianness**: Little-Endian for all multi-byte integers and floats.
- **Max Datagram Size**: `<= 1200 bytes` (no IP fragmentation).
- **Header (23 bytes fixed)**:
```text
Offset  Size  Field       Type  Notes
0       2     magic       u16   0x4C57 ('W','L' -> LE bytes 0x57, 0x4C)
2       1     version     u8    1
3       1     type        u8    MsgType (1..18)
4       1     flags       u8    bit 0 = reliable (1 = reliable, 0 = unreliable)
5       8     sessionId   u64   0 before handshake
13      2     seq         u16   16-bit wrap-safe sequence
15      2     ack         u16   latest remote seq received
17      4     ackBits     u32   bitmask of 32 prior seqs (bit i = ack - 1 - i)
21      2     payloadLen  u16   payload byte length (Header + payloadLen <= 1200)
```

## 2. Handshake & Security
```mermaid
sequenceDiagram
    participant C as Client
    participant S as Go Match Server
    C->>S: Hello (padded >= 512 B, sessionId=0)
    S-->>C: Challenge (HMAC cookie <= 64 B, valid 10s, zero state allocated)
    C->>S: Join {cookie, EdDSA ticket}
    S-->>C: Welcome {sessionId, playerId, weaponTableHash, weapons[]}
```
- **Honesty Note**: The 64-bit random `sessionId` bound to source IP:port + seq window protects against **off-path** spoofing, **not** an on-path attacker (payloads are unencrypted in v1; DTLS/QUIC arrives in Phase 12).

## 3. Reliability Layer (Gaffer-Style)
- Wrap-safe 16-bit comparison: `((a > b) && (a - b <= 32768)) || ((a < b) && (b - a > 32768))`.
- Per-message `reliable` flag: reliable queue capped at **64** pending messages (overflow disconnects client); `RTO = max(100 ms, 2 * smoothedRTT)`, max **8** retransmits.
- Unreliable messages (`PlayerState`, `Ping`, `Pong`, `MatchState`) are never resent.

## 4. Message Types
| ID | Name | Reliable | Source | Purpose |
| :---: | :--- | :---: | :--- | :--- |
| 1 | `Hello` | No | Additive (Handshake) | Padded `>= 512 B` anti-amplification trigger |
| 2 | `Challenge` | No | Additive (Handshake) | Returns stateless HMAC cookie |
| 3 | `Join` | Yes | Required | `{cookie, ticket}` |
| 4 | `Welcome` | Yes | Additive (Handshake) | `{sessionId, playerId, team, weaponTableHash, weaponIds[]}` |
| 5 | `Reject` | No | Additive (Handshake) | `{reasonCode, message}` (never larger than triggering request) |
| 6 | `Ping` | No | Additive (ClockSync) | `{clientTimeNs u64}` (also used by `udp_smoke.py`) |
| 7 | `Pong` | No | Additive (ClockSync) | `{clientTimeNs u64, serverTimeMs u32}` |
| 8 | `PlayerState` | No | Required | `{posX/Y/Z i16 cm, yaw/pitch u16, flags u8 (aim/reload)}` (hint only) |
| 9 | `ShotClaim` | Yes | Required (+additions) | `{shotSeq u32, weaponIdx u8, targetId u8 (0=miss), hitZone u8, confidencePct u8, distanceCm u16, clientTimestamp u64}` |
| 10 | `ShotAck` | Yes | Additive (Feedback) | `{shotSeq u32, result u8 (Accepted/Missed/Rejected/Throttled/FriendlyFire), remainingAmmo u16}` |
| 11 | `DamageEvent` | Yes | Required | `{shooterId u8, targetId u8, hitZone u8, damage u16, remainingHp u16, remainingShield u16, killed u8}` |
| 12 | `Respawn` | Yes | Required | `{playerId u8, spawnProtectionMs u16}` |
| 13 | `RespawnRequest` | Yes | Additive | Client requests respawn after delay |
| 14 | `Reload` | Yes | Additive | Client requests reload |
| 15 | `Equip` | Yes | Additive | `{weaponIdx u8}` |
| 16 | `MatchState` | No | Required | 10 Hz snapshot `{phase u8, remainingSec u16, playerCount u8, players[]}` |
| 17 | `Leave` | Yes | Additive | Graceful disconnect |
| 18 | `Kick` | Yes | Additive | `{reason u8}` |
