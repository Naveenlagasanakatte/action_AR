# Light Wars AR — Incident Response

- **Severity Levels**:
  - `SEV-1 (Critical)`: Auth bypass, data loss, backend/match-server total outage, privacy leak.
  - `SEV-2 (High)`: Matchmaking/UDP failures, elevated 5xx (`>5%`), tick overruns (`>1/s`), IAP verification down.
  - `SEV-3 (Medium/Low)`: Non-blocking UI or single-feature degradation.
- **Detection**: Prometheus alerts ([alerts.yml](file:///d:/my%20code/mygame/infra/monitoring/alerts.yml)) + structured JSON logs (`X-Request-ID`).
- **Response Loop**: Detect -> Triage -> Mitigate (rollback or traffic drain) -> Verify `/health`, `/ready`, `/metrics` -> Post-incident review.
