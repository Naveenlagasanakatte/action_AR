# Phase 01 — Foundation

## 1. What Was Built
- **Monorepo Root**: `README.md`, `.gitignore`, `.gitattributes` (Git LFS binary rules + forced LF text line endings), `.env.example`, `docker-compose.yml` (`postgres:16-alpine`, `redis:7-alpine`, `backend-api`, `match-server` on `7777/udp`), `Makefile` (`up`, `down`, `test`, `lint`), and `.agent/rules/lightwars.md`.
- **Unity 6 Client (`/unity-client`)**:
  - `ProjectSettings/ProjectVersion.txt` (`6000.0.32f1`), `Packages/manifest.json` (URP `17.0.3`, AR Foundation `6.0.4`, ARCore `6.0.4`, ARKit `6.0.4`, Input System `1.11.2`, Sentis `2.1.2`, Test Framework `1.4.5`).
  - Mobile URP quality tier assets (`Assets/Settings/URP_Mobile_{High,Med,Low}.asset`): no real-time shadows, HDR on, SRP Batcher on, bloom + single color grade.
  - 7 assembly definitions under `Assets/Scripts/{Core,AR,Vision,Combat,Net,UI,Meta}` with `README.md` in each; `UI` and `Meta` do not reference `Net`.
  - `Core`: `ServiceLocator`, `EventBus` (zero-alloc `Publish`, safe mid-dispatch `Unsubscribe`), `Bootstrap`, `Log` (release-stripped `Debug`/`Info`).
  - `Tests/EditMode`: `ServiceLocatorTests.cs`, `EventBusTests.cs`.
- **Backend API (`/backend-api`, FastAPI / Python 3.12)**:
  - App factory (`app/main.py`), `pydantic-settings` config (`app/config.py`), structured JSON logging (`app/logging_config.py`), request-ID middleware, CORS disabled by default, `GET /health` and `GET /ready` (Postgres + Redis checks), `pytest` suite (`tests/test_health.py`), `pyproject.toml` (ruff), multi-stage non-root `Dockerfile`.
- **Match Server (`/match-server`, Go 1.22+)**:
  - `cmd/match-server/main.go` (`UDP_ADDR`, default `:7777`, graceful `SIGINT`/`SIGTERM` shutdown) and `internal/echo` (1500-byte UDP echo placeholder for the Phase 8 protocol, zero goroutine leaks, table-driven test with `-race`), multi-stage non-root `Dockerfile`.
- **Infra & CI (`/.github/workflows`, `/infra`)**:
  - `infra/postgres/init.sql` placeholder, `infra/scripts/udp_smoke.py`.
  - `backend.yml`, `match-server.yml`, `compose-smoke.yml`, and `unity.yml` (disabled with `if: false`; add `UNITY_LICENSE`, `UNITY_EMAIL`, `UNITY_PASSWORD` secrets and remove `if: false` to enable).

## 2. Unity Player Settings Notes (Configured in Editor)
- Scripting Backend: **IL2CPP**
- Target Architecture: **ARM64**
- Android Graphics APIs: **Vulkan** with **OpenGLES3** fallback; Min API Level **Android 7.0 (API 24)**
- iOS Target Minimum Version: **iOS 14.0+**
- Color Space: **Linear**

## 3. How to Run
```bash
cp .env.example .env
make up
curl http://localhost:8000/health
curl http://localhost:8000/ready
python infra/scripts/udp_smoke.py
make down
```

## 4. Test Results (Observed in This Environment)
### FastAPI Backend (`pytest`)
```text
============================= test session starts =============================
platform win32 -- Python 3.14.6, pytest-8.4.2, pluggy-1.7.0 -- C:\Users\Naveen\AppData\Local\Programs\Python\Python314\python.exe
rootdir: D:\my code\mygame\backend-api
configfile: pyproject.toml
testpaths: tests
collected 3 items

tests/test_health.py::test_health_returns_ok_with_version_and_uptime PASSED [ 33%]
tests/test_health.py::test_ready_returns_200_when_postgres_and_redis_healthy PASSED [ 66%]
tests/test_health.py::test_ready_returns_503_when_dependency_fails PASSED [100%]

======================== 3 passed, 1 warning in 0.49s =========================
```

### Unity `.asmdef` Dependency Check & Workflow YAML Validation
```text
Asmdefs: ['LightWars.AR', 'LightWars.Combat', 'LightWars.Core', 'LightWars.Meta', 'LightWars.Net', 'LightWars.UI', 'LightWars.Vision']
DAG & UI/Meta isolation OK
Valid YAML workflows: ['backend.yml', 'compose-smoke.yml', 'match-server.yml', 'unity.yml']
```

## 5. Assumptions & Known Gaps
- `go`, `docker`, `ruff`, `actionlint`, and Unity 6 Editor are not installed on `PATH` in this CLI environment, so `go test -race ./...`, `docker compose up --build`, `ruff check`, `actionlint`, and Unity EditMode tests were not executed locally and must be run on a dev/CI host with those toolchains.
- `backend-api/app/config.py` uses `pydantic-settings` when installed (including in Docker) and includes a lightweight `pydantic.BaseModel` fallback for local Python environments missing `pydantic-settings`.

## 6. Next Phase
- **Phase 02 — AR Integration & Realism Core**: Depth occlusion, plane-mesh occlusion fallback, light estimation, shadow-catcher grounding, camera-feed matching, and One-Euro pose stabilization.

## 7. Manual Device / Editor Checklist
- [ ] Open `/unity-client` in Unity Hub with **Unity 6000.0 LTS**: confirm no console errors.
- [ ] Package Manager shows **URP**, **AR Foundation**, **ARCore**, **ARKit**, **Input System**, and **Sentis** (`com.unity.sentis` `2.1.2`) resolved.
- [ ] **Test Runner > EditMode**: all Core tests (`ServiceLocatorTests`, `EventBusTests`) pass.
- [ ] Switch platform to **Android** (IL2CPP, ARM64, Vulkan + GLES3, API 24+, Linear) and **iOS** (IL2CPP, ARM64, iOS 14+, Linear): project imports with no errors.
- [ ] `git lfs ls-files` shows binary assets tracked after adding a test PNG.
- [ ] Run `docker compose up --build`, verify `curl localhost:8000/health` (200), `curl localhost:8000/ready` (200), `python infra/scripts/udp_smoke.py` (echo OK), and `go test -race ./...` in `/match-server`.
