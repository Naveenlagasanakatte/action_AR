package room

import (
	"context"
	"log/slog"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/sim"
)

// Runner executes a single room's isolated 20-30 Hz monotonic-deadline tick loop.
type Runner struct {
	State        *sim.RoomState
	Inbox        chan func(*sim.RoomState, int64)
	SkippedTicks int64
	MaxTickDur   time.Duration
}

func NewRunner(state *sim.RoomState) *Runner {
	return &Runner{
		State: state,
		Inbox: make(chan func(*sim.RoomState, int64), 256),
	}
}

func (r *Runner) Run(ctx context.Context, onEnded func(*sim.RoomState)) {
	defer func() {
		if rec := recover(); rec != nil {
			slog.Error("room panic recovered", "match_id", r.State.MatchID, "panic", rec)
		}
	}()

	interval := time.Second / time.Duration(max(20, r.State.Cfg.TickHz))
	nextDeadline := time.Now().Add(interval)
	events := make([]sim.OutEvent, 0, 32)
	dtMs := interval.Milliseconds()

	for {
		wait := time.Until(nextDeadline)
		if wait > 0 {
			timer := time.NewTimer(wait)
			select {
			case <-ctx.Done():
				timer.Stop()
				return
			case <-timer.C:
			}
		}

		// Skip if late by > 3 ticks (prevent spiral of death)
		now := time.Now()
		if late := now.Sub(nextDeadline); late > 3*interval {
			skips := int64(late / interval)
			r.SkippedTicks += skips
			nextDeadline = now.Add(interval)
		} else {
			nextDeadline = nextDeadline.Add(interval)
		}

		t0 := time.Now()
		nowMs := t0.UnixMilli()
	drain:
		for {
			select {
			case fn := <-r.Inbox:
				fn(r.State, nowMs)
			default:
				break drain
			}
		}

		events = r.State.StepTick(nowMs, dtMs, events[:0])
		_ = events
		dur := time.Since(t0)
		if dur > r.MaxTickDur {
			r.MaxTickDur = dur
		}
		if dur > 25*time.Millisecond {
			slog.Warn("slow room tick", "match_id", r.State.MatchID, "dur_ms", dur.Milliseconds())
		}

		if r.State.Phase == sim.PhaseClosed {
			if onEnded != nil {
				onEnded(r.State)
			}
			return
		}
	}
}
