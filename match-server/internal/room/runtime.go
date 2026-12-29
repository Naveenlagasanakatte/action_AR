package room

import (
	"context"
	"errors"
	"log/slog"
	"sync/atomic"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/proto"
	"github.com/lightwars/lightwars/match-server/internal/sim"
)

const (
	DefaultInboxCap         = 256
	DefaultCriticalInboxCap = 64
	MaxNormalDrainPerTick   = 256
	MatchStateTargetHz      = 10
)

// EventSink receives authoritative per-tick events and optional 10 Hz MatchState snapshots.
// Implementations must not block on network I/O.
type EventSink func(matchID string, events []sim.OutEvent, matchState *proto.MatchState)

// EventCommand mutates RoomState and appends any resulting OutEvents to the reusable slice.
type EventCommand func(rs *sim.RoomState, nowMs int64, events []sim.OutEvent) []sim.OutEvent

var (
	ErrRoomClosed = errors.New("room closed")
	ErrInboxFull  = errors.New("room inbox full")
	ErrRoomFull   = errors.New("room full")
)

type joinReply struct {
	slot uint8
	err  error
}

// Runner executes a single room's isolated 20-30 Hz monotonic-deadline tick loop.
// It is the sole owner of mutable sim.RoomState; all external mutations must be
// submitted through criticalInbox (joins/reconnects/disconnects) or inbox
// (high-volume gameplay commands).
type Runner struct {
	matchID       string
	state         *sim.RoomState
	inbox         chan EventCommand
	criticalInbox chan func(*sim.RoomState, int64)
	eventSink     EventSink
	done          chan struct{}
	closing       atomic.Bool

	SkippedTicks atomic.Int64
	MaxTickDurNs atomic.Int64
	DroppedInbox atomic.Int64
	DroppedCrit  atomic.Int64
}

func NewRunner(state *sim.RoomState) *Runner {
	return &Runner{
		matchID:       state.MatchID,
		state:         state,
		inbox:         make(chan EventCommand, DefaultInboxCap),
		criticalInbox: make(chan func(*sim.RoomState, int64), DefaultCriticalInboxCap),
		done:          make(chan struct{}),
	}
}

// SetEventSink configures the non-blocking outbound event sink before calling Run.
func (r *Runner) SetEventSink(sink EventSink) {
	r.eventSink = sink
}

func (r *Runner) MatchID() string       { return r.matchID }
func (r *Runner) Done() <-chan struct{} { return r.done }
func (r *Runner) IsClosing() bool       { return r.closing.Load() }

// Enqueue submits a non-critical gameplay mutation without blocking the caller.
// Returns false if the room is closing or the inbox is saturated.
func (r *Runner) Enqueue(fn func(*sim.RoomState, int64)) bool {
	if fn == nil {
		return false
	}
	return r.EnqueueEvent(func(rs *sim.RoomState, nowMs int64, events []sim.OutEvent) []sim.OutEvent {
		fn(rs, nowMs)
		return events
	})
}

// EnqueueEvent submits a gameplay command that may append OutEvents to the runner's
// preallocated event slice. Non-blocking; returns false if closing or saturated.
func (r *Runner) EnqueueEvent(fn EventCommand) bool {
	if fn == nil || r.closing.Load() {
		return false
	}
	select {
	case <-r.done:
		return false
	case r.inbox <- fn:
		return true
	default:
		r.DroppedInbox.Add(1)
		return false
	}
}

// SubmitCritical submits a critical lifecycle mutation (join/reconnect/disconnect)
// on the dedicated critical queue, bounding wait by ctx.
func (r *Runner) SubmitCritical(ctx context.Context, fn func(*sim.RoomState, int64)) error {
	if fn == nil {
		return nil
	}
	if r.closing.Load() {
		return ErrRoomClosed
	}
	select {
	case <-r.done:
		return ErrRoomClosed
	case r.criticalInbox <- fn:
		return nil
	case <-ctx.Done():
		r.DroppedCrit.Add(1)
		return ErrInboxFull
	}
}

// AddOrReconnectPlayer serializes player join/reconnect through the room owner
// goroutine and waits for the assigned slot (or ErrRoomClosed / ErrRoomFull).
func (r *Runner) AddOrReconnectPlayer(ctx context.Context, userID, team string, lo []uint8, nowMs int64) (uint8, error) {
	var loCopy [3]uint8
	loCount := min(len(loCopy), len(lo))
	copy(loCopy[:loCount], lo[:loCount])

	reply := make(chan joinReply, 1)
	err := r.SubmitCritical(ctx, func(rs *sim.RoomState, _ int64) {
		slot := rs.AddOrReconnectPlayer(userID, team, loCopy[:loCount], nowMs)
		if slot == 0 {
			reply <- joinReply{err: ErrRoomFull}
			return
		}
		reply <- joinReply{slot: slot}
	})
	if err != nil {
		return 0, err
	}

	select {
	case res := <-reply:
		return res.slot, res.err
	case <-r.done:
		return 0, ErrRoomClosed
	case <-ctx.Done():
		return 0, ctx.Err()
	}
}

// MarkPlayerDisconnected marks a player disconnected while retaining their
// roster entry. Uses criticalInbox with a non-blocking send so callers (e.g.,
// idle reaper) never stall.
func (r *Runner) MarkPlayerDisconnected(userID string, nowMs int64, cutoffMs int64) bool {
	if r.closing.Load() {
		return false
	}
	select {
	case <-r.done:
		return false
	case r.criticalInbox <- func(rs *sim.RoomState, _ int64) {
		rs.MarkPlayerDisconnected(userID, nowMs, cutoffMs)
	}:
		return true
	default:
		r.DroppedCrit.Add(1)
		return false
	}
}

func (r *Runner) Run(ctx context.Context, onEnded func(*sim.RoomState)) {
	defer func() {
		r.closing.Store(true)
		close(r.done)
	}()
	defer func() {
		if rec := recover(); rec != nil {
			slog.Error("room panic recovered", "match_id", r.matchID, "panic", rec)
		}
	}()

	tickHz := max(20, r.state.Cfg.TickHz)
	interval := time.Second / time.Duration(tickHz)
	matchStateEvery := max(1, tickHz/MatchStateTargetHz)
	var tickCount int64
	nextDeadline := time.Now().Add(interval)
	events := make([]sim.OutEvent, 0, 64)
	dtMs := interval.Milliseconds()

	for {
		wait := time.Until(nextDeadline)
		if wait > 0 {
			timer := time.NewTimer(wait)
			select {
			case <-ctx.Done():
				timer.Stop()
				r.closing.Store(true)
				return
			case <-timer.C:
			}
		}

		// Skip if late by > 3 ticks (prevent spiral of death)
		now := time.Now()
		if late := now.Sub(nextDeadline); late > 3*interval {
			skips := int64(late / interval)
			r.SkippedTicks.Add(skips)
			nextDeadline = now.Add(interval)
		} else {
			nextDeadline = nextDeadline.Add(interval)
		}

		t0 := time.Now()
		nowMs := t0.UnixMilli()
		events = events[:0]

		// Always drain critical lifecycle queue before gameplay queue.
	drainCritical:
		for {
			select {
			case fn := <-r.criticalInbox:
				fn(r.state, nowMs)
			default:
				break drainCritical
			}
		}

		// Bound normal gameplay drain per tick so floods cannot starve simulation.
		for i := 0; i < MaxNormalDrainPerTick; i++ {
			select {
			case fn := <-r.inbox:
				events = fn(r.state, nowMs, events)
			default:
				i = MaxNormalDrainPerTick
			}
		}

		events = r.state.StepTick(nowMs, dtMs, events)

		var msPtr *proto.MatchState
		if tickCount%int64(matchStateEvery) == 0 {
			ms := r.state.BuildMatchState(nowMs)
			msPtr = &ms
		}
		tickCount++

		if r.eventSink != nil && (len(events) > 0 || msPtr != nil) {
			r.eventSink(r.matchID, events, msPtr)
		}
		dur := time.Since(t0)
		for {
			prev := r.MaxTickDurNs.Load()
			if dur.Nanoseconds() <= prev || r.MaxTickDurNs.CompareAndSwap(prev, dur.Nanoseconds()) {
				break
			}
		}
		if dur > 25*time.Millisecond {
			slog.Warn("slow room tick", "match_id", r.matchID, "dur_ms", dur.Milliseconds())
		}

		if r.state.Phase == sim.PhaseClosed {
			r.closing.Store(true)
			if onEnded != nil {
				onEnded(r.state)
			}
			return
		}
	}
}
