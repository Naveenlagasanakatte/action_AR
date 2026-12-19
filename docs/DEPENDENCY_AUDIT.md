# Light Wars AR — Dependency & Supply-Chain Audit

- **Python (`/backend-api/requirements.txt`)**: `fastapi==0.140.0`, `uvicorn[standard]==0.34.0`, `pydantic-settings==2.7.1`, `SQLAlchemy[asyncio]==2.0.59`, `alembic==1.20.1`, `asyncpg==0.30.0`, `redis==5.2.1`, `PyJWT[crypto]==2.15.1`, `segno==1.6.6`. All pinned; `pip-audit` added in `.github/workflows/security.yml`.
- **Go (`/match-server/go.mod`)**: `go 1.22`, `github.com/golang-jwt/jwt/v5 v5.3.1`. `govulncheck ./...` added in `.github/workflows/security.yml`.
- **Unity (`/unity-client/Packages/manifest.json`)**: `com.unity.render-pipelines.universal 17.0.3`, `com.unity.xr.arfoundation 6.0.4`, `com.unity.xr.arcore 6.0.4`, `com.unity.xr.arkit 6.0.4`, `com.unity.inputsystem 1.11.2`, `com.unity.sentis 2.1.2`.
- **ML Models**: License gate (`ModelLicenseGate.cs`) blocks AGPL/GPL/CC-NC models; no third-party proprietary weights committed.
- *Local CLI note*: `pip-audit` and `govulncheck` are not installed on local `PATH` and run via GitHub Actions `security.yml`.
