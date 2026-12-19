# Light Wars AR — In-App Purchases (IAP)

- **State Machine**: `Created -> Pending -> Verification -> Granted`, plus `Cancelled`, `Failed`, `Rejected`, `Refunded`, `Revoked` (`PurchaseTransaction` in Postgres + `IapService` in Unity `LightWars.Meta`).
- **Backend Verification**: `POST /v1/iap/verify` and `POST /v1/iap/restore` route to `IReceiptVerifier` (`AppleStoreVerifier` stub, `GooglePlayVerifier` stub, `SandboxReceiptVerifier` for `ENV != production`).
- **Security**: `UNIQUE(platform, store_transaction_id)` prevents duplicate transaction replay; `purchase_token_hash` stores SHA-256 only; entitlements (`player_entitlements`) are revoked on `refunded`/`revoked` status.
- **External Dependencies**: Production Apple App Store Server API v2 and Google Play Developer API require store credentials (`APPLE_ISSUER_ID`/`KEY_ID`/`PRIVATE_KEY`, `GOOGLE_SERVICE_ACCOUNT_JSON`), and Unity requires adding `com.unity.purchasing` in Package Manager.
