# Light Wars AR — Bug Triage & Known Issues

| ID | Severity | Component | Description | Status |
| :--- | :--- | :--- | :--- | :--- |
| LW-001 | High | Unity Client | `com.unity.purchasing` not yet added to `manifest.json`; IAP uses `SandboxStoreBridge` until live store SDK + keys are configured. | Open (External SDK/Keys) |
| LW-002 | High | AR Multiplayer | Cross-device spatial alignment uses `HostOriginFallbackProvider` until `ICloudAnchorBackend` credentials are provisioned. | Open (External Infra) |
| LW-003 | Medium | Match Server | UDP `v1` lacks DTLS/QUIC encryption (off-path spoofing protected via `sessionId`+IP only). | Open (Planned post-RC) |
| LW-004 | Medium | CI / Build | Unity 6 Editor compilation, `go test -race`, and Android/iOS builds not executed in local CLI (no Unity/Go/Xcode installed). | Open (Environment) |
