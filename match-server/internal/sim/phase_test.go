package sim

import (
	"testing"

	"github.com/lightwars/lightwars/match-server/internal/config"
)

func TestPhase_NewRoomDoesNotLeaveWaitingImmediately(t *testing.T) {
	cfg, _ := config.Load()
	const epochMs int64 = 1_700_000_000_000

	// Unanchored NewRoomState anchors on first StepTick instead of using 0.
	r1 := NewRoomState("m1", "ffa", 2, cfg, 1)
	r1.AddOrReconnectPlayer("u1", "none", []uint8{0}, epochMs)
	r1.StepTick(epochMs, 50, nil)
	if r1.Phase != PhaseWaiting {
		t.Fatalf("NewRoomState left PhaseWaiting on first tick: got %v", r1.Phase)
	}
	if r1.PhaseStartMs != epochMs {
		t.Fatalf("expected PhaseStartMs=%d, got %d", epochMs, r1.PhaseStartMs)
	}

	// Anchored NewRoomStateAt starts at createdMs.
	r2 := NewRoomStateAt("m2", "ffa", 2, cfg, 1, epochMs)
	r2.AddOrReconnectPlayer("u1", "none", []uint8{0}, epochMs)
	r2.StepTick(epochMs, 50, nil)
	if r2.Phase != PhaseWaiting || r2.Transitions != 0 {
		t.Fatalf("NewRoomStateAt left PhaseWaiting prematurely: phase=%v transitions=%d", r2.Phase, r2.Transitions)
	}
}

func TestPhase_WaitingTimeoutExactBoundary(t *testing.T) {
	cfg, _ := config.Load()
	const startMs int64 = 1_750_000_000_000
	r := NewRoomStateAt("m1", "ffa", 2, cfg, 1, startMs)
	r.AddOrReconnectPlayer("u1", "none", []uint8{0}, startMs)

	r.StepTick(startMs+WaitingTimeoutMs-1, 50, nil)
	if r.Phase != PhaseWaiting {
		t.Fatalf("expected PhaseWaiting at -1ms, got %v", r.Phase)
	}

	r.StepTick(startMs+WaitingTimeoutMs, 50, nil)
	if r.Phase != PhaseCountdown || r.PhaseStartMs != startMs+WaitingTimeoutMs || r.Transitions != 1 {
		t.Fatalf("unexpected transition at boundary: phase=%v start=%d transitions=%d", r.Phase, r.PhaseStartMs, r.Transitions)
	}
}

func TestPhase_ZeroExpectedPlayersDoesNotStartCountdownEarly(t *testing.T) {
	cfg, _ := config.Load()
	const startMs int64 = 500_000
	r := NewRoomStateAt("m1", "ffa", 0, cfg, 1, startMs)
	r.StepTick(startMs+1000, 50, nil)
	if r.Phase != PhaseWaiting {
		t.Fatalf("expected PhaseWaiting with 0 expected players, got %v", r.Phase)
	}
}

func TestPhase_FullLifecycleDeterministicBoundaries(t *testing.T) {
	cfg, _ := config.Load()
	const t0 int64 = 1_800_000_000_000
	r := NewRoomStateAt("m1", "ffa", 2, cfg, 7, t0)
	r.AddOrReconnectPlayer("u1", "none", []uint8{0}, t0)
	r.AddOrReconnectPlayer("u2", "none", []uint8{0}, t0+100)

	// ExpectedPlayers met -> Countdown starts at tick timestamp
	tCountdown := t0 + 150
	r.StepTick(tCountdown, 50, nil)
	if r.Phase != PhaseCountdown || r.PhaseStartMs != tCountdown || r.Transitions != 1 {
		t.Fatalf("expected PhaseCountdown at %d, got phase=%v start=%d transitions=%d", tCountdown, r.Phase, r.PhaseStartMs, r.Transitions)
	}

	// Just before Countdown ends
	r.StepTick(tCountdown+CountdownMs-1, 50, nil)
	if r.Phase != PhaseCountdown || r.Transitions != 1 {
		t.Fatalf("Countdown ended early: phase=%v transitions=%d", r.Phase, r.Transitions)
	}

	// Exact Countdown -> Playing boundary
	tPlay := tCountdown + CountdownMs
	r.StepTick(tPlay, 50, nil)
	if r.Phase != PhasePlaying || r.PlayStartMs != tPlay || r.PhaseStartMs != tPlay || r.Transitions != 2 {
		t.Fatalf("expected PhasePlaying at %d, got phase=%v playStart=%d phaseStart=%d transitions=%d", tPlay, r.Phase, r.PlayStartMs, r.PhaseStartMs, r.Transitions)
	}

	// Just before MatchDurationSec ends
	playDurMs := int64(cfg.MatchDurationSec) * 1000
	r.StepTick(tPlay+playDurMs-1, 50, nil)
	if r.Phase != PhasePlaying || r.Transitions != 2 {
		t.Fatalf("Playing ended early: phase=%v transitions=%d", r.Phase, r.Transitions)
	}

	// Exact Playing -> Ended boundary
	tEnd := tPlay + playDurMs
	r.StepTick(tEnd, 50, nil)
	if r.Phase != PhaseEnded || r.EndedAtMs != tEnd || r.PhaseStartMs != tEnd || r.Transitions != 3 {
		t.Fatalf("expected PhaseEnded at %d, got phase=%v endedAt=%d phaseStart=%d transitions=%d", tEnd, r.Phase, r.EndedAtMs, r.PhaseStartMs, r.Transitions)
	}

	// Repeated ticks at same timestamp must not duplicate transitions or overwrite EndedAtMs
	r.StepTick(tEnd, 50, nil)
	r.finishMatch(tEnd + 5000)
	if r.Phase != PhaseEnded || r.EndedAtMs != tEnd || r.Transitions != 3 {
		t.Fatalf("finishMatch was not idempotent: phase=%v endedAt=%d transitions=%d", r.Phase, r.EndedAtMs, r.Transitions)
	}

	// Just before Ended -> Closed boundary
	r.StepTick(tEnd+EndedLingerMs-1, 50, nil)
	if r.Phase != PhaseEnded || r.Transitions != 3 {
		t.Fatalf("Ended closed early: phase=%v transitions=%d", r.Phase, r.Transitions)
	}

	// Exact Ended -> Closed boundary
	tClose := tEnd + EndedLingerMs
	r.StepTick(tClose, 50, nil)
	if r.Phase != PhaseClosed || r.PhaseStartMs != tClose || r.Transitions != 4 {
		t.Fatalf("expected PhaseClosed at %d, got phase=%v start=%d transitions=%d", tClose, r.Phase, r.PhaseStartMs, r.Transitions)
	}

	// Terminal state stays Closed on repeated ticks
	r.StepTick(tClose, 50, nil)
	r.StepTick(tClose+60_000, 50, nil)
	if r.Phase != PhaseClosed || r.Transitions != 4 {
		t.Fatalf("PhaseClosed drifted: phase=%v transitions=%d", r.Phase, r.Transitions)
	}
}

func TestPhase_RepeatedSameTimestampAndManualPlayAnchor(t *testing.T) {
	cfg, _ := config.Load()
	const t0 int64 = 9_999_999_000

	r := NewRoomStateAt("m1", "ffa", 2, cfg, 1, t0)
	r.AddOrReconnectPlayer("u1", "none", []uint8{0}, t0)
	for i := 0; i < 10; i++ {
		r.StepTick(t0, 50, nil)
	}
	if r.Phase != PhaseWaiting || r.Transitions != 0 {
		t.Fatalf("repeated ticks at same timestamp caused transition: phase=%v transitions=%d", r.Phase, r.Transitions)
	}

	// Manually jumping into PhasePlaying without PlayStartMs anchors on first tick.
	rManual := NewRoomState("m2", "ffa", 2, cfg, 1)
	rManual.Phase = PhasePlaying
	rManual.StepTick(t0, 50, nil)
	if rManual.Phase != PhasePlaying || rManual.PlayStartMs != t0 {
		t.Fatalf("manual PhasePlaying did not anchor PlayStartMs: phase=%v playStart=%d", rManual.Phase, rManual.PlayStartMs)
	}
}
