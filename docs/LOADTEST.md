# Light Wars AR — Match Server Load Testing & Budgets

## 1. Initial Budgets (Reference: 2 vCPU / 2 GB Container, Configurable)
- **Workload**: `100 rooms x 4 bots` at `20 Hz` (`50 ms` tick) for `10 minutes`.
- **Tick Duration**: `p99 <= 5 ms`, `max <= 25 ms`, `0` skipped ticks.
- **CPU / Memory**: `CPU <= 60%`, `RSS <= 300 MB`, `0` panics.
- **Bandwidth**: Downstream `<= 4 KB/s` per client, Upstream `<= 3 KB/s` per client, `0` kernel UDP drops (`netstat -su`).

## 2. Running the Load Test
```bash
cd match-server
go run ./cmd/loadtest -rooms=100 -bots=4 -duration=10m
# Ramp test to find rooms-per-vCPU knee:
go run ./cmd/loadtest -rooms=200 -bots=4 -duration=2m
go run ./cmd/loadtest -rooms=400 -bots=4 -duration=2m
```

## 3. Network Impairment (`netsim` & `tc netem`)
- In-process tests use `internal/netsim` (`100 ms +- 30 ms` jitter, `5%` loss, `1%` reorder).
- On a real Linux VPS interface (`eth0`):
  ```bash
  sudo tc qdisc add dev eth0 root netem delay 100ms 30ms distribution normal loss 5% reorder 1%
  # Remove after test:
  sudo tc qdisc del dev eth0 root
  ```
