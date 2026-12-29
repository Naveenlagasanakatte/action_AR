package room

import (
	"context"
	"errors"
	"fmt"
	"sync"
	"testing"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/config"
	"github.com/lightwars/lightwars/match-server/internal/sim"
)

func TestRoom_ConcurrentJoinReconnectAndGameplay(t *testing.T) {
	cfg, _ := config.Load()
	cfg.TickHz = 30
	st := sim.NewRoomStateAt("m-race", "ffa", 4, cfg, 1, time.Now().UnixMilli())
	r := NewRunner(st)

	ctx, cancel := context.WithCancel(context.Background())
	ended := make(chan struct{})
	go func() {
		r.Run(ctx, nil)
		close(ended)
	}()

	var wg sync.WaitGroup
	for i := 0; i < 4; i++ {
		wg.Add(1)
		go func(idx int) {
			defer wg.Done()
			uid := fmt.Sprintf("u-%d", idx)
			jctx, jcancel := context.WithTimeout(ctx, 2*time.Second)
			defer jcancel()
			slot, err := r.AddOrReconnectPlayer(jctx, uid, "none", []uint8{0}, time.Now().UnixMilli())
			if err != nil || slot == 0 {
				t.Errorf("AddOrReconnectPlayer(%s) failed: slot=%d err=%v", uid, slot, err)
				return
			}
			for j := 0; j < 20; j++ {
				r.Enqueue(func(rs *sim.RoomState, nowMs int64) {
					_ = rs.PlayerCount
				})
			}
			r.MarkPlayerDisconnected(uid, time.Now().UnixMilli(), 0)
			slot2, err := r.AddOrReconnectPlayer(jctx, uid, "none", []uint8{0}, time.Now().UnixMilli())
			if err != nil || slot2 != slot {
				t.Errorf("reconnect(%s) mismatch: got slot=%d want=%d err=%v", uid, slot2, slot, err)
			}
		}(i)
	}
	wg.Wait()

	cancel()
	select {
	case <-ended:
	case <-time.After(2 * time.Second):
		t.Fatal("room goroutine did not exit on cancel")
	}
}

func TestRoom_IdleDisconnectRetainsRosterAndReconnects(t *testing.T) {
	cfg, _ := config.Load()
	const t0 int64 = 1_700_000_000_000
	st := sim.NewRoomStateAt("m-idle", "ffa", 2, cfg, 1, t0)
	r := NewRunner(st)

	ctx, cancel := context.WithCancel(context.Background())
	ended := make(chan struct{})
	go func() {
		r.Run(ctx, nil)
		close(ended)
	}()

	jctx, jcancel := context.WithTimeout(ctx, 2*time.Second)
	defer jcancel()
	slot1, err := r.AddOrReconnectPlayer(jctx, "u1", "none", []uint8{0}, t0)
	if err != nil || slot1 != 1 {
		t.Fatalf("join u1 failed: slot=%d err=%v", slot1, err)
	}

	// Stale disconnect cutoff (< LastJoinMs) must leave u1 connected.
	staleDone := make(chan struct{})
	if err := r.SubmitCritical(jctx, func(rs *sim.RoomState, _ int64) {
		rs.MarkPlayerDisconnected("u1", t0+6000, t0-1)
		close(staleDone)
	}); err != nil {
		t.Fatalf("SubmitCritical stale failed: %v", err)
	}
	<-staleDone

	checkConnected := func(want bool) {
		ch := make(chan struct {
			conn  bool
			count int
		}, 1)
		if err := r.SubmitCritical(jctx, func(rs *sim.RoomState, _ int64) {
			ch <- struct {
				conn  bool
				count int
			}{conn: rs.Players[0].Connected, count: rs.PlayerCount}
		}); err != nil {
			t.Fatalf("SubmitCritical check failed: %v", err)
		}
		got := <-ch
		if got.count != 1 {
			t.Fatalf("roster entry was removed: PlayerCount=%d, want 1", got.count)
		}
		if got.conn != want {
			t.Fatalf("Connected=%v, want %v", got.conn, want)
		}
	}
	checkConnected(true)

	// Valid idle disconnect marks Connected=false and retains roster entry.
	discDone := make(chan struct{})
	if err := r.SubmitCritical(jctx, func(rs *sim.RoomState, _ int64) {
		rs.MarkPlayerDisconnected("u1", t0+6000, t0+1000)
		close(discDone)
	}); err != nil {
		t.Fatalf("SubmitCritical disconnect failed: %v", err)
	}
	<-discDone
	checkConnected(false)

	// Reconnect restores the exact same slot and Connected=true.
	slotRe, err := r.AddOrReconnectPlayer(jctx, "u1", "none", []uint8{0}, t0+7000)
	if err != nil || slotRe != slot1 {
		t.Fatalf("reconnect failed: slot=%d want=%d err=%v", slotRe, slot1, err)
	}
	checkConnected(true)

	cancel()
	<-ended
}

func TestRoom_InboxSaturationDoesNotLoseCriticalJoins(t *testing.T) {
	cfg, _ := config.Load()
	st := sim.NewRoomStateAt("m-sat", "ffa", 2, cfg, 1, time.Now().UnixMilli())
	r := NewRunner(st)

	// Fill normal inbox completely before starting the runner loop.
	for i := 0; i < DefaultInboxCap; i++ {
		if !r.Enqueue(func(*sim.RoomState, int64) {}) {
			t.Fatalf("expected enqueue %d to succeed", i)
		}
	}
	if r.Enqueue(func(*sim.RoomState, int64) {}) {
		t.Fatal("expected enqueue beyond capacity to fail without blocking")
	}
	if r.DroppedInbox.Load() != 1 {
		t.Fatalf("expected DroppedInbox=1, got %d", r.DroppedInbox.Load())
	}

	ctx, cancel := context.WithCancel(context.Background())
	ended := make(chan struct{})
	go func() {
		r.Run(ctx, nil)
		close(ended)
	}()

	jctx, jcancel := context.WithTimeout(ctx, 2*time.Second)
	defer jcancel()
	slot, err := r.AddOrReconnectPlayer(jctx, "critical-user", "none", []uint8{0}, time.Now().UnixMilli())
	if err != nil || slot != 1 {
		t.Fatalf("critical join failed under saturated gameplay inbox: slot=%d err=%v", slot, err)
	}

	cancel()
	<-ended
}

func TestRoom_CleanupRacingWithPacketHandling(t *testing.T) {
	cfg, _ := config.Load()
	st := sim.NewRoomStateAt("m-close", "ffa", 2, cfg, 1, time.Now().UnixMilli())
	r := NewRunner(st)

	ctx, cancel := context.WithCancel(context.Background())
	ended := make(chan struct{})
	go func() {
		r.Run(ctx, nil)
		close(ended)
	}()

	var wg sync.WaitGroup
	for i := 0; i < 6; i++ {
		wg.Add(1)
		go func(id int) {
			defer wg.Done()
			for j := 0; j < 100; j++ {
				_ = r.Enqueue(func(*sim.RoomState, int64) {})
				jctx, jcancel := context.WithTimeout(context.Background(), 100*time.Millisecond)
				_, err := r.AddOrReconnectPlayer(jctx, fmt.Sprintf("u-%d", id), "none", []uint8{0}, time.Now().UnixMilli())
				jcancel()
				if err != nil && !errors.Is(err, ErrRoomClosed) && !errors.Is(err, ErrRoomFull) && !errors.Is(err, context.DeadlineExceeded) && !errors.Is(err, ErrInboxFull) {
					t.Errorf("unexpected error during room close race: %v", err)
				}
			}
		}(i)
	}

	time.Sleep(30 * time.Millisecond)
	cancel()
	<-ended
	wg.Wait()

	// After close, all new mutations must cleanly fail with ErrRoomClosed.
	if r.Enqueue(func(*sim.RoomState, int64) {}) {
		t.Fatal("expected Enqueue on closed room to return false")
	}
	_, err := r.AddOrReconnectPlayer(context.Background(), "late", "none", []uint8{0}, time.Now().UnixMilli())
	if !errors.Is(err, ErrRoomClosed) {
		t.Fatalf("expected ErrRoomClosed after exit, got %v", err)
	}
}
