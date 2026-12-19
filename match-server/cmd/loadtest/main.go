package main

import (
	"flag"
	"fmt"
	"os"
	"sort"
	"sync"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/bot"
	"github.com/lightwars/lightwars/match-server/internal/config"
	"github.com/lightwars/lightwars/match-server/internal/sim"
)

func main() {
	numRooms := flag.Int("rooms", 100, "number of rooms")
	botsPerRoom := flag.Int("bots", 4, "bots per room")
	duration := flag.Duration("duration", 10*time.Second, "test duration")
	flag.Parse()

	cfg, _ := config.Load()
	cfg.MatchDurationSec = int(duration.Seconds()) + 60

	var wg sync.WaitGroup
	var mu sync.Mutex
	samples := make([]time.Duration, 0, (*numRooms)*200)
	var skipped int64

	deadline := time.Now().Add(*duration)
	for r := 0; r < *numRooms; r++ {
		st := sim.NewRoomState(fmt.Sprintf("m-%d", r), "ffa", *botsPerRoom, cfg, int64(r+1))
		st.Phase = sim.PhasePlaying
		bots := make([]*bot.Bot, *botsPerRoom)
		for b := 0; b < *botsPerRoom; b++ {
			kind := bot.Honest
			if b == *botsPerRoom-1 {
				kind = bot.Cheater
			}
			slot := st.AddOrReconnectPlayer(fmt.Sprintf("u-%d-%d", r, b), "none", []uint8{0}, time.Now().UnixMilli())
			bots[b] = &bot.Bot{Slot: slot, Kind: kind}
		}

		wg.Add(1)
		go func(state *sim.RoomState, bs []*bot.Bot) {
			defer wg.Done()
			interval := 50 * time.Millisecond
			next := time.Now().Add(interval)
			events := make([]sim.OutEvent, 0, 16)
			for time.Now().Before(deadline) {
				if wait := time.Until(next); wait > 0 {
					time.Sleep(wait)
				}
				now := time.Now()
				if late := now.Sub(next); late > 3*interval {
					mu.Lock()
					skipped += int64(late / interval)
					mu.Unlock()
					next = now.Add(interval)
				} else {
					next = next.Add(interval)
				}
				t0 := time.Now()
				nowMs := t0.UnixMilli()
				for i, bt := range bs {
					target := bs[(i+1)%len(bs)].Slot
					if claim, ok := bt.NextShot(nowMs, target); ok {
						events, _ = state.HandleShotClaim(bt.Slot, claim, nowMs, nowMs, events[:0])
					}
				}
				events = state.StepTick(nowMs, 50, events[:0])
				dur := time.Since(t0)
				mu.Lock()
				samples = append(samples, dur)
				mu.Unlock()
			}
		}(st, bots)
	}

	wg.Wait()
	sort.Slice(samples, func(i, j int) bool { return samples[i] < samples[j] })
	n := len(samples)
	if n == 0 {
		os.Exit(1)
	}
	p50 := samples[n/2]
	p95 := samples[int(float64(n-1)*0.95)]
	p99 := samples[int(float64(n-1)*0.99)]
	maxD := samples[n-1]

	fmt.Printf("Loadtest (%d rooms x %d bots, %d ticks): p50=%s p95=%s p99=%s max=%s skipped=%d\n",
		*numRooms, *botsPerRoom, n, p50, p95, p99, maxD, skipped)
	if p99 > 50*time.Millisecond {
		os.Exit(1)
	}
}
