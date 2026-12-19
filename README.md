# Light Wars AR

Phone-based AR laser-tag game (iOS ARKit + Android ARCore) targeting **60 FPS** on mid-range mobile devices with physically grounded AR realism.

## Monorepo Layout
- `unity-client/` — Unity 6 (6000.0 LTS) Mobile URP + AR Foundation + Sentis client
- `backend-api/` — FastAPI (Python 3.12) control-plane service
- `match-server/` — Go 1.22+ authoritative UDP match server (Phase 1: UDP echo placeholder)
- `infra/` — Postgres init placeholder & smoke test scripts
- `docs/` — Architecture, asset license registry, and phase reports (`PHASE_NN.md`)
- `.github/workflows/` — CI pipelines

## Quickstart
```bash
cp .env.example .env
make up
curl http://localhost:8000/health
curl http://localhost:8000/ready
python infra/scripts/udp_smoke.py
make down
```
