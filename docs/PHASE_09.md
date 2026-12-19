# Phase 09 — Multiplayer Client Integration

## What Was Built
- **`LightWars.Core`**: `MultiplayerContracts.cs`, `MultiplayerEvents.cs` (network state, room info, `INetworkTransport`, `ITokenStore`, `ISharedAnchorProvider`, `IRemotePlayerPoseSource`, `ILobbyGateway`, server combat/match events).
- **`LightWars.Net`**: `NetworkMessageSerializer`, `PacketSequencer`, `NetworkAcknowledgementManager`, `NetworkTimeoutHandler`, `NetworkReconnectionManager`, `UdpNetworkTransport`, `TokenStore`, `HttpApiClient`, `NetworkSessionManager`, `NetworkEventDispatcher`, `NetworkStateSynchronizer`, `NetworkConnectionManager`, `NetworkManager`, `MultiplayerShotSink`.
- **`LightWars.AR` / `LightWars.Vision`**: `SharedAnchorCalibrationController` (+ `HostOriginFallbackProvider`), `MultiplayerTargetAttributor`.
- **`LightWars.Meta` / `LightWars.UI`**: `LobbyController`, `LobbyScreen`, `CalibrationScreen`, `MultiplayerHudOverlay`, `DisconnectRecoveryScreen`.
- **Tests**: `LightWars.Net.Tests.asmdef` + `NetworkSerializerTests`, `SequencerAndAckTests`, `SessionReconnectAndSyncTests`, `TargetAttributorAndAuthTests`.

## Verification Results (Local CLI)
- **Asmdef DAG check**: `19` `.asmdef` files verified acyclic (`DAG acyclic: True`); `LightWars.UI` and `LightWars.Meta` have zero reference to `LightWars.Net`.
- **Protocol golden vector**: `Ping` 31-byte LE encoding matches `docs/test-vectors/protocol/vectors.json` (`574c0106000000000000000000010000000000000008008096980000000000`).
- **Unity EditMode runner**: Not executed locally because Unity 6 Editor (`6000.0.32f1`) is not installed in this terminal environment.

## Known Gaps / Honest Limitations
1. Cross-device AR spatial alignment uses `HostOriginFallbackProvider` in development until an `ICloudAnchorBackend` (Cloud Anchors / QR marker) is configured with credentials.
2. Unity EditMode test suite and Android/iOS builds must be executed in Unity 6 Editor / CI.

## Manual Device Checklist (>= 2 Physical Devices)
- [ ] Open `/unity-client` in Unity 6 (`6000.0.32f1`): zero compiler errors; all `LightWars.Net.Tests` pass in Test Runner > EditMode.
- [ ] Start backend (`docker compose up -d` for FastAPI + Go match-server + Postgres + Redis) and point `NetworkManager.backendBaseUrl` to host LAN IP.
- [ ] **Auth & Lobby (2+ Android/iOS phones)**: Guest auth succeeds; Host creates FFA (2–4) and Teams (up to 6) rooms; 6-char room code & QR join work; Ready/Unready syncs; Host Start disabled until >=2 ready.
- [ ] **AR Calibration**: Camera permission & AR tracking checked; fallback banner clearly visible when using `HostOriginFallbackProvider`; Recalibrate resets origin cleanly.
- [ ] **Combat & Authority**: Trigger pull plays optimistic flash/audio/haptic immediately; server `ShotAck`/`DamageEvent`/`Respawn`/`MatchState` drive HUD HP, shield, ammo, timer, kills, and winner; teammates cannot damage each other in Teams mode.
- [ ] **Recovery**: Airplane mode / backgrounding triggers `DisconnectRecoveryScreen` (`Reconnecting`), and restoring network reconnects cleanly without crash.
