# Light Wars AR — Privacy Data Map

| Data Category | Where Processed | Transmitted Off-Device? | Storage & Retention |
| :--- | :--- | :--- | :--- |
| **Camera Frames (`XRCpuImage` 320x320/416x416)** | On-device `CameraFrameProvider` + `SentisPersonDetector` | **Never** | Transient in-memory `FrameRingBuffer` (4 slots), disposed immediately |
| **Shot Claims & AR Poses** | Unity -> Go UDP (`:7777`) | Yes (numeric `ShotClaim` & quantized `PlayerState`) | Ephemeral in-memory room state; aggregated stats saved on match end |
| **Account & Profile** | FastAPI + PostgreSQL | Yes (HTTPS) | `users`, `auth_identities`, `refresh_tokens`; anonymized on `DELETE /v1/me` |
| **Inventory, Loadouts & IAP** | FastAPI + PostgreSQL | Yes (HTTPS) | `player_inventory`, `user_loadouts`, `purchase_transactions` (SHA-256 token hash only; no card data) |
| **Leaderboards** | FastAPI + Redis + PostgreSQL | Yes (HTTPS) | `lb:global` / `leaderboard_scores` (durable), `lb:daily` (48h TTL), `lb:weekly` (14d TTL) |
