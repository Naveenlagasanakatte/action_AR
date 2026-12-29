package room

import (
	"context"
	"sync/atomic"
	"testing"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/config"
	"github.com/lightwars/lightwars/match-server/internal/proto"
	"github.com/lightwars/lightwars/match-server/internal/sim"
)

func TestRoom_EventSinkForwardsEventsAndMatchStateCadence(t *testing.T) {
	cfg, _ := config.Load()
	cfg.TickHz = 20 // matchStateEvery = 2 ticks -> 10 Hz
	st := sim.NewRoomStateAt("m-events", "ffa", 2, cfg, 1, time.Now().UnixMilli())
	st.Phase = sim.PhasePlaying
	r := NewRunner(st)

	var (
		shotAckCount  atomic.Int64
		damageCount   atomic.Int64
		matchStateCnt atomic.Int64
	)
	r.SetEventSink(func(matchID string, events []sim.OutEvent, ms *proto.MatchState) {
		if matchID != "m-events" {
			t.Errorf("unexpected matchID %q", matchID)
		}
		for _, ev := range events {
			switch ev.Kind {
			case proto.MsgShotAck:
				shotAckCount.Add(1)
			case proto.MsgDamageEvent:
				damageCount.Add(1)
			}
		}
		if ms != nil {
			matchStateCnt.Add(1)
		}
	})

	ctx, cancel := context.WithCancel(context.Background())
	ended := make(chan struct{})
	go func() {
		r.Run(ctx, nil)
		close(ended)
	}()

	jctx, jcancel := context.WithTimeout(ctx, 2*time.Second)
	defer jcancel()
	if _, err := r.AddOrReconnectPlayer(jctx, "u1", "none", []uint8{0}, time.Now().UnixMilli()); err != nil {
		t.Fatalf("join u1: %v", err)
	}
	if _, err := r.AddOrReconnectPlayer(jctx, "u2", "none", []uint8{0}, time.Now().UnixMilli()); err != nil {
		t.Fatalf("join u2: %v", err)
	}

	if !r.EnqueueEvent(func(rs *sim.RoomState, nowMs int64, events []sim.OutEvent) []sim.OutEvent {
		events, _ = rs.HandleShotClaim(1, proto.ShotClaim{
			ShotSeq:       1,
			WeaponIdx:     0,
			TargetID:      2,
			HitZone:       1,
			ConfidencePct: 90,
			DistanceCm:    500,
		}, nowMs, nowMs, events)
		return events
	}) {
		t.Fatal("EnqueueEvent failed")
	}

	time.Sleep(350 * time.Millisecond)
	cancel()
	<-ended

	if shotAckCount.Load() != 1 || damageCount.Load() != 1 {
		t.Fatalf("expected ShotAck=1 Damage=1, got ShotAck=%d Damage=%d", shotAckCount.Load(), damageCount.Load())
	}
	// ~350ms at 10 Hz should emit ~3-4 snapshots (never 0, never every tick).
	if ms := matchStateCnt.Load(); ms < 2 || ms > 5 {
		t.Fatalf("unexpected MatchState count for 350ms at 10 Hz: %d", ms)
	}
}
