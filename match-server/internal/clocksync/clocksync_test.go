package clocksync

import (
	"math"
	"testing"
)

func TestEstimator_InitialFallbackNoRewind(t *testing.T) {
	var e Estimator
	if e.HasSamples() {
		t.Fatal("expected no samples initially")
	}
	const fallbackMs int64 = 1_700_000_000_000
	if got := e.ToServerTimeMsOrFallback(12_345_678, fallbackMs); got != fallbackMs {
		t.Fatalf("expected fallback %d without samples, got %d", fallbackMs, got)
	}
	if got := e.ToServerTimeNs(5_000); got != 5_000 {
		t.Fatalf("expected pass-through without samples, got %d", got)
	}
}

func TestEstimator_ValidAndInvalidSamples(t *testing.T) {
	var e Estimator

	// Invalid samples must be rejected cleanly.
	invalid := [][3]int64{
		{0, 1000, 100},
		{1000, 0, 100},
		{-10, 1000, 100},
		{1000, 2000, 0},
		{1000, 2000, -5},
		{1000, 2000, MaxReasonableRTTNs + 1},
	}
	for i, tc := range invalid {
		if e.TryRecordSample(tc[0], tc[1], tc[2]) {
			t.Fatalf("invalid sample %d (%v) was accepted", i, tc)
		}
	}
	if e.HasSamples() {
		t.Fatal("expected no accepted samples after invalid inputs")
	}

	// Valid samples: lowest-RTT sample defines offset.
	const clientBase int64 = 10_000_000_000 // 10s
	const serverBase int64 = 50_000_000_000 // 50s -> true offset = +40s
	if !e.TryRecordSample(clientBase, serverBase+50_000_000, 100_000_000) {
		t.Fatal("expected 100ms RTT sample to be accepted")
	}
	if !e.TryRecordSample(clientBase+1_000_000_000, serverBase+1_010_000_000, 20_000_000) {
		t.Fatal("expected 20ms RTT sample to be accepted")
	}
	if want := int64(40_000_000_000); e.BestOffsetNs() != want {
		t.Fatalf("BestOffsetNs = %d, want %d", e.BestOffsetNs(), want)
	}
	if got := e.ToServerTimeMsOrFallback(uint64(clientBase+2_000_000_000), 999); got != 52_000 {
		t.Fatalf("ToServerTimeMsOrFallback = %d, want 52000", got)
	}

	// Invalid query timestamps safely fall back instead of overflowing/rewinding.
	if got := e.ToServerTimeMsOrFallback(0, 777); got != 777 {
		t.Fatalf("expected fallback 777 for zero timestamp, got %d", got)
	}
	if got := e.ToServerTimeMsOrFallback(uint64(math.MaxInt64)+1, 777); got != 777 {
		t.Fatalf("expected fallback 777 for overflowing timestamp, got %d", got)
	}
}
