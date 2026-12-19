# Light Wars AR — Infrastructure Cost Estimate (10,000 MAU)

*Note: Estimates below are modeled from AWS `us-east-1` On-Demand pricing checked on `2026-12-19` (`aws.amazon.com`), not actual cloud invoices.*

## 1. Traffic Assumptions
- **MAU**: `10,000` | **DAU**: `1,500` (~15% stickiness) | **Peak CCU**: `120` players (~30 concurrent 4-player rooms).
- **Avg Match**: `6 min`, `3` matches/DAU/day -> `4,500` matches/day.

## 2. Monthly Cost Scenarios (`us-east-1` On-Demand)
| Component | Low (Dev/Beta) | Expected (10k MAU) | High (3x Peak) | Unit Reference (`2026-12-19`) |
| :--- | ---: | ---: | ---: | :--- |
| **FastAPI (`t4g.small` x1–2)** | \$12.27 | \$24.54 | \$49.08 | ~\$0.0168/hr (`t4g.small`) |
| **Go Match Server (`c6g.medium` / `t4g.small`)** | \$12.27 | \$24.82 | \$74.46 | Dedicated UDP-capable compute |
| **PostgreSQL RDS (`db.t4g.micro`–`small` + 20 GB gp3)** | \$14.50 | \$29.00 | \$58.00 | ~\$0.016–0.017/hr (`db.t4g.micro`) + gp3 |
| **Redis ElastiCache (`cache.t4g.small`)** | \$12.85 | \$18.69 | \$37.38 | ~\$0.0176/hr (Valkey) / \$0.0256/hr (Redis OSS) |
| **Bandwidth, Backups & Logs** | \$5.00 | \$15.00 | \$45.00 | Egress + automated snapshots |
| **Estimated Monthly Total** | **~\$56.89** | **~\$112.05** | **~\$263.92** | Excludes Apple/Google developer fees |
