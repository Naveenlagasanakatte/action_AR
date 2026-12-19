# Light Wars AR — Release Checklist (`0.12.0-rc1`)

| Area | Check | Status | Evidence / Blocker |
| :--- | :--- | :--- | :--- |
| **Code** | Secret scan & `.asmdef` DAG (`release_audit.py`) | **Passed** | `No sensitive files`, `21 asmdefs acyclic`, `3 weapons` |
| **Backend** | `pytest backend-api/tests/ -v` | **Passed** (19 passed, 1 skipped) | 1 skipped requires Docker Postgres/Redis |
| **Backend** | Alembic `0001`–`0003` live `upgrade head` | **Not tested** | Requires live Postgres 16 container |
| **Match Server** | `go test -race ./...` + `FuzzDecodePacket` + `loadtest` | **Not tested** | `go` binary not installed on local `PATH` |
| **Unity** | Unity 6 compile + EditMode Test Runner | **Not tested** | Unity 6 Editor not installed locally |
| **Builds** | Android APK/AAB & iOS Xcode archive | **Blocked** | Requires Unity 6 + Android SDK / macOS Xcode + signing keys |
| **Field QA** | Physical Android/iOS soak & 5-player usability | **Not tested** | Requires physical devices |
| **Ops** | Prometheus `/metrics`, alerts, prod compose, backup scripts | **Passed** (config) | Live staging deploy pending user approval |
