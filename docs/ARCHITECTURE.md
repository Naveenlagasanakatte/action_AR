# Light Wars AR — System Architecture

## 1. High-Level Topology

```mermaid
flowchart LR
    subgraph Device["On-Device Mobile Client (iOS / Android)"]
        CamIMU["Camera + IMU Sensors"]
        ML["On-Device ML (Sentis 12-15 Hz)\n320x320 Async CPU Image"]
        Unity["Unity 6 Client (60 FPS)\nURP + AR Foundation"]
        CamIMU --> Unity
        CamIMU -->|Async Downscale| ML
        ML -->|Torso Box + Color Sig| Unity
    end

    subgraph Backend["Dual-Plane Backend"]
        API["FastAPI Control Plane\n(:8000 REST)"]
        Match["Authoritative Go Match Server\n(:7777/udp @ 20-30 Hz)"]
        PG[("PostgreSQL 16")]
        Redis[("Redis 7")]
        API --> PG
        API --> Redis
        Match --> Redis
    end

    Unity -->|Auth / Store / Matchmaking| API
    Unity <-->|Pose & Shot Intents / State| Match
```

## 2. Authoritative Shot Validation Data Flow
1. **Trigger Pull (Client, 0 ms)**: Unity plays optimistic local feedback (muzzle flash, audio, haptic) and captures the latest `12–15 Hz` ML human detection + torso RGB/HSV color signature.
2. **Shot Intent (Client -> Go UDP Match Server)**: Client sends `ShotIntent` (origin, direction, timestamp, visual ML bounding box flag, observed color signature). Camera frames **never** leave the device.
3. **Server Validation (Go Match Server, 20–30 Hz)**:
   - Verifies player is alive, has ammo, and respects fire-rate cooldown.
   - Projects ray against other players' shared-AR poses and checks color-signature match.
   - Awards hit credit and broadcasts authoritative hit/score state back to clients.

## 3. Decisions & Assumptions
| Area | Decision / Assumption | Rationale |
| :--- | :--- | :--- |
| **Unity Version** | `6000.0.32f1` (Unity 6.0 LTS) | Long-term mobile URP & AR Foundation 6.0 support |
| **Sentis Package** | `com.unity.sentis` `2.1.2` | Official Unity 6.0 Sentis ID prior to `2.2+` rename to `com.unity.ai.inference` |
| **Player Settings** | IL2CPP, ARM64, Vulkan + GLES3 fallback, Android API 24+, iOS 14+, Linear color | Required for 60 FPS mobile URP HDR & ARCore/ARKit |
| **Assembly Boundaries** | `Core` at base; `UI` and `Meta` cannot reference `Net` | Enforces decoupled event-driven architecture via `EventBus` |
| **UDP Echo Placeholder** | Go `internal/echo` (`:7777/udp`) | Validates UDP Docker/networking in Phase 1 before Phase 8 match protocol |

## 4. Phase 9 Multiplayer Client Integration
- `LightWars.Net` (`HttpApiClient` + `NetworkConnectionManager` + `NetworkStateSynchronizer` + `MultiplayerShotSink`) connects Unity to FastAPI (`/v1`) and the Go UDP match server (`v1` binary protocol).
- `LightWars.UI` and `LightWars.Meta` communicate exclusively via `ILobbyGateway` and `EventBus` in `LightWars.Core`.
- See [MULTIPLAYER_CLIENT.md](file:///d:/my%20code/mygame/docs/MULTIPLAYER_CLIENT.md) and [AR_MULTIPLAYER_CALIBRATION.md](file:///d:/my%20code/mygame/docs/AR_MULTIPLAYER_CALIBRATION.md).

## 5. Phase 10 Progression, Economy, Leaderboards & IAP
- Server-authoritative XP, level-ups, coin payouts, MVP selection, inventory, 3-slot loadouts, Redis-backed leaderboards (with PostgreSQL durable reconciliation), and IAP receipt verification live in FastAPI (`/v1/me/*`, `/v1/weapons/*/unlock`, `/v1/leaderboards/*`, `/v1/iap/*`).
- Go match-server validates tactical item ownership, charges, and cooldowns (`MsgTacticalUse = 19`, `MsgTacticalEvent = 20`).
- See [BALANCE.md](file:///d:/my%20code/mygame/docs/BALANCE.md) and [PHASE_10.md](file:///d:/my%20code/mygame/docs/PHASE_10.md).

## 6. Phase 11 UX, Safety Gate, Onboarding & Accessibility
- `NavigationService` (`LightWars.Meta`) enforces `Splash -> Onboarding -> HomeHub -> ModeSelection -> SafetyGate -> Calibration -> InGameHud`.
- `RuntimeSafetyGuard` (`LightWars.AR`) locks gameplay on tracking loss, low light, camera interruption, thermal critical, or app backgrounding.
- See [UI_ARCHITECTURE.md](file:///d:/my%20code/mygame/docs/UI_ARCHITECTURE.md), [SAFETY_AND_PRIVACY.md](file:///d:/my%20code/mygame/docs/SAFETY_AND_PRIVACY.md), and [PHASE_11.md](file:///d:/my%20code/mygame/docs/PHASE_11.md).

## 7. Phase 12 Observability, Security & Release Infrastructure
- Prometheus `/metrics` endpoints on FastAPI (`:8000/metrics`) and Go match-server (`:8082/metrics`) scraped via [prometheus.yml](file:///d:/my%20code/mygame/infra/monitoring/prometheus.yml) with alerting in [alerts.yml](file:///d:/my%20code/mygame/infra/monitoring/alerts.yml).
- Production/staging compose ([docker-compose.prod.yml](file:///d:/my%20code/mygame/infra/deploy/docker-compose.prod.yml)), backup/restore scripts, security CI ([security.yml](file:///d:/my%20code/mygame/.github/workflows/security.yml)), and [PHASE_12.md](file:///d:/my%20code/mygame/docs/PHASE_12.md).
