# Light Wars AR — Network Testing Guide

## 1. Automated EditMode Tests (`unity-client/Assets/Tests/EditMode/`)
- `NetworkSerializerTests.cs`: Verifies Phase 8 `Ping` golden vector (`574c0106000000000000000000010000000000000008008096980000000000`), `ShotClaim` 18-byte layout, `Hello >= 512 B` padding, and invalid/truncated/bad-magic/bad-version rejection.
  - *Note*: `docs/test-vectors/protocol/vectors.json` `shot_claim` example uses an older draft `type=3, len=17`; the authoritative Phase 8 Go server (`match-server/internal/proto/codec.go`) uses `MsgShotClaim=9, len=18`, which Unity matches byte-for-byte.
- `SequencerAndAckTests.cs`: 16-bit sequence wraparound, 32-bit `ackBits`, duplicate/stale rejection, 64-slot reliable queue cap, RTO retransmission.
- `SessionReconnectAndSyncTests.cs`: Deterministic `FakeNetworkTransport` + `FakeTimeSource` testing `Hello -> Challenge -> Join -> Welcome`, idle timeout -> `Reconnecting`, and `MultiplayerShotSink` miss/hit submission.
- `TargetAttributorAndAuthTests.cs`: Ambiguity rejection, Teams friendly-fire filtering, room-code validation, `401` single-flight refresh.

## 2. Running Tests
```powershell
Unity -batchmode -runTests -testPlatform EditMode -projectPath unity-client -testResults results.xml
```
*(Unity Editor is not installed in this CLI environment; tests are verified structurally and via Python protocol/DAG checks.)*
