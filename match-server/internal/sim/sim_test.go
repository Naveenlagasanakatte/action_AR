package sim

import (
	"testing"

	"github.com/lightwars/lightwars/match-server/internal/anticheat"
	"github.com/lightwars/lightwars/match-server/internal/config"
	"github.com/lightwars/lightwars/match-server/internal/proto"
)

func TestSim_TableDrivenRejectionRulesAndBoundaries(t *testing.T) {
	cfg, _ := config.Load()

	cases := []struct {
		name       string
		setup      func(r *RoomState)
		claim      proto.ShotClaim
		claimMs    int64
		nowMs      int64
		wantReason anticheat.ReasonCode
	}{
		{
			name:       "valid body hit",
			claim:      proto.ShotClaim{ShotSeq: 1, WeaponIdx: 0, TargetID: 2, HitZone: 1, ConfidencePct: 50, DistanceCm: 500},
			claimMs:    10_000,
			nowMs:      10_000,
			wantReason: anticheat.ReasonNone,
		},
		{
			name:       "stale claim 351ms rejected",
			claim:      proto.ShotClaim{ShotSeq: 1, WeaponIdx: 0, TargetID: 2, HitZone: 1, ConfidencePct: 80, DistanceCm: 500},
			claimMs:    9_649,
			nowMs:      10_000,
			wantReason: anticheat.ReasonStaleClaim,
		},
		{
			name:       "future claim +51ms rejected",
			claim:      proto.ShotClaim{ShotSeq: 1, WeaponIdx: 0, TargetID: 2, HitZone: 1, ConfidencePct: 80, DistanceCm: 500},
			claimMs:    10_051,
			nowMs:      10_000,
			wantReason: anticheat.ReasonFutureClaim,
		},
		{
			name: "duplicate shotSeq",
			setup: func(r *RoomState) {
				r.Players[0].HasShot = true
				r.Players[0].LastShotSeq = 5
			},
			claim:      proto.ShotClaim{ShotSeq: 5, WeaponIdx: 0, TargetID: 2, HitZone: 1, ConfidencePct: 80, DistanceCm: 500},
			claimMs:    10_000,
			nowMs:      10_000,
			wantReason: anticheat.ReasonDuplicateShot,
		},
		{
			name: "fire rate exceeded (pistol 250ms, spaced 247ms)",
			setup: func(r *RoomState) {
				r.Players[0].HasShot = true
				r.Players[0].LastShotSeq = 1
				r.Players[0].LastShotClaimMs = 10_000
			},
			claim:      proto.ShotClaim{ShotSeq: 2, WeaponIdx: 0, TargetID: 2, HitZone: 1, ConfidencePct: 80, DistanceCm: 500},
			claimMs:    10_247,
			nowMs:      10_247,
			wantReason: anticheat.ReasonFireRateExceeded,
		},
		{
			name: "ammo empty",
			setup: func(r *RoomState) {
				r.Players[0].Ammo[0] = 0
			},
			claim:      proto.ShotClaim{ShotSeq: 1, WeaponIdx: 0, TargetID: 2, HitZone: 1, ConfidencePct: 80, DistanceCm: 500},
			claimMs:    10_000,
			nowMs:      10_000,
			wantReason: anticheat.ReasonAmmoEmpty,
		},
		{
			name:       "confidence 49% rejected",
			claim:      proto.ShotClaim{ShotSeq: 1, WeaponIdx: 0, TargetID: 2, HitZone: 1, ConfidencePct: 49, DistanceCm: 500},
			claimMs:    10_000,
			nowMs:      10_000,
			wantReason: anticheat.ReasonLowConfidence,
		},
		{
			name:       "out of range (> 15 * 1.1 = 16.5m)",
			claim:      proto.ShotClaim{ShotSeq: 1, WeaponIdx: 0, TargetID: 2, HitZone: 1, ConfidencePct: 90, DistanceCm: 1651},
			claimMs:    10_000,
			nowMs:      10_000,
			wantReason: anticheat.ReasonOutOfRange,
		},
		{
			name: "friendly fire in teams mode",
			setup: func(r *RoomState) {
				r.Mode = "teams"
				r.Players[0].Team = "blue"
				r.Players[1].Team = "blue"
			},
			claim:      proto.ShotClaim{ShotSeq: 1, WeaponIdx: 0, TargetID: 2, HitZone: 1, ConfidencePct: 90, DistanceCm: 500},
			claimMs:    10_000,
			nowMs:      10_000,
			wantReason: anticheat.ReasonFriendlyFire,
		},
		{
			name:       "self hit rejected",
			claim:      proto.ShotClaim{ShotSeq: 1, WeaponIdx: 0, TargetID: 1, HitZone: 1, ConfidencePct: 90, DistanceCm: 500},
			claimMs:    10_000,
			nowMs:      10_000,
			wantReason: anticheat.ReasonSelfHit,
		},
	}

	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			r := NewRoomState("m1", "ffa", 2, cfg, 1)
			r.Phase = PhasePlaying
			r.AddOrReconnectPlayer("u1", "none", []uint8{0}, 0)
			r.AddOrReconnectPlayer("u2", "none", []uint8{0}, 0)
			if tc.setup != nil {
				tc.setup(r)
			}
			_, got := r.HandleShotClaim(1, tc.claim, tc.claimMs, tc.nowMs, nil)
			if got != tc.wantReason {
				t.Fatalf("got reason=%v, want %v", got, tc.wantReason)
			}
		})
	}
}

func TestSim_ZeroAllocsTickAndValidation(t *testing.T) {
	cfg, _ := config.Load()
	r := NewRoomState("m1", "ffa", 6, cfg, 42)
	r.Phase = PhasePlaying
	for i := 0; i < 6; i++ {
		r.AddOrReconnectPlayer("u", "none", []uint8{0}, 0)
	}
	events := make([]OutEvent, 0, 32)
	allocs := testing.AllocsPerRun(100, func() {
		events = r.StepTick(1000, 50, events[:0])
	})
	if allocs != 0 {
		t.Fatalf("expected 0 allocs/op in StepTick, got %v", allocs)
	}
}
