# Light Wars AR — Launch Plan

1. **Stage 1 — Internal Testing (Current Target)**: Run Unity 6 Editor tests, `docker compose up --build`, `go test -race ./...`, and Android/iOS dev builds on local team devices.
2. **Stage 2 — Staging Validation**: Deploy `docker-compose.prod.yml` to staging, run `loadtest` (100 rooms x 4 bots), and verify Prometheus alerts.
3. **Stage 3 — Closed Beta**: Complete physical-device indoor/outdoor field tests & 5-player usability test; provision Cloud Anchor & sandbox IAP keys.
4. **Stage 4 — Store Submission**: Set Android Target API 36, attach Privacy Policy URL, complete Play Data Safety & Apple App Privacy forms; obtain explicit user approval before upload.
5. **Stage 5 — Production Release**: Phased rollout (10% -> 50% -> 100%) with active monitoring.
