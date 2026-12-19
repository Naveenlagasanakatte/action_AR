package main

import (
	"context"
	"flag"
	"fmt"
	"os"
	"sort"
	"sync"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/protocol"
	"github.com/lightwars/lightwars/match-server/internal/room"
)

func main() {
	numRooms := flag.Int("rooms", 100, "number of simulated rooms")
	botsPerRoom := flag.Int("bots", 4, "bots per room")
	duration := flag.Duration("duration", 5*time.Second, "loadtest duration")
	flag.Parse()

	weapons := map[string]room.WeaponSpec{
		"smg": {WeaponID: "smg", Damage: 12, FireRateMs: 80, MagSize: 30, ReloadMs: 1800},
	}

	ctx, cancel := context.WithTimeout(context.Background(), *duration)
	defer cancel()

	var wg sync.WaitGroup
	var mu sync.Mutex
	tickSamples := make([]time.Duration, 0, (*numRooms)*100)

	for rIdx := 0; rIdx < *numRooms; rIdx++ {
		rm := room.NewRoom(fmt.Sprintf("room-%d", rIdx), "ffa", *duration, weapons)
		base := time.Now().Add(-5 * time.Second)
		for b := 0; b < *botsPerRoom; b++ {
			rm.AddPlayer(fmt.Sprintf("bot-%d", b), "none", "smg", nil, base)
		}

		wg.Add(1)
		go func(r *room.Room) {
			defer wg.Done()
			ticker := time.NewTicker(room.TickInterval)
			defer ticker.Stop()
			for {
				select {
				case <-ctx.Done():
					return
				case now := <-ticker.C:
					t0 := time.Now()
					for b := 0; b < *botsPerRoom; b++ {
						r.UpdatePlayerState(protocol.PlayerStateMsg{
							PlayerID: fmt.Sprintf("bot-%d", b),
							PosX:     float32(b),
							PosZ:     2.0,
						}, now)
					}
					_, _ = r.ValidateAndApplyShot(protocol.ShotClaimMsg{
						ShooterID:         "bot-0",
						TargetID:          "bot-1",
						HitZone:           0,
						WeaponID:          "smg",
						ClientTimestampNs: now.UnixNano(),
						Confidence:        0.85,
					}, now)
					r.StepTick(now)
					dur := time.Since(t0)

					mu.Lock()
					tickSamples = append(tickSamples, dur)
					mu.Unlock()
				}
			}
		}(rm)
	}

	wg.Wait()
	sort.Slice(tickSamples, func(i, j int) bool { return tickSamples[i] < tickSamples[j] })
	n := len(tickSamples)
	if n == 0 {
		fmt.Println("No tick samples recorded.")
		os.Exit(1)
	}
	p50 := tickSamples[n/2]
	p95 := tickSamples[int(float64(n-1)*0.95)]
	p99 := tickSamples[int(float64(n-1)*0.99)]

	fmt.Printf("Loadtest (%d rooms x %d bots, %d ticks): p50=%s p95=%s p99=%s (budget=%s)\n",
		*numRooms, *botsPerRoom, n, p50, p95, p99, room.TickInterval)
	if p99 >= room.TickInterval {
		fmt.Fprintln(os.Stderr, "FAIL: p99 tick duration exceeded 50ms (20 Hz) budget!")
		os.Exit(1)
	}
}
