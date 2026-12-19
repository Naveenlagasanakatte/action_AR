package room

import (
	"testing"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/protocol"
)

func testWeapons() map[string]WeaponSpec {
	return map[string]WeaponSpec{
		"pistol": {WeaponID: "pistol", Damage: 20, FireRateMs: 250, MagSize: 12, ReloadMs: 1200},
	}
}

func TestShotValidation_TableDrivenAllRejectionRules(t *testing.T) {
	baseTime := time.Unix(1_700_000_000, 0)

	tests := []struct {
		name       string
		setup      func(r *Room)
		claim      protocol.ShotClaimMsg
		at         time.Time
		wantReject RejectReason
	}{
		{
			name:       "valid body shot",
			claim:      protocol.ShotClaimMsg{ShooterID: "p1", TargetID: "p2", HitZone: 0, WeaponID: "pistol", ClientTimestampNs: baseTime.Add(3 * time.Second).UnixNano(), Confidence: 0.9},
			at:         baseTime.Add(3 * time.Second),
			wantReject: RejectNone,
		},
		{
			name: "fire rate violation",
			setup: func(r *Room) {
				r.Players["p1"].LastShotAt = baseTime.Add(2950 * time.Millisecond)
			},
			claim:      protocol.ShotClaimMsg{ShooterID: "p1", TargetID: "p2", WeaponID: "pistol", ClientTimestampNs: baseTime.Add(3 * time.Second).UnixNano(), Confidence: 0.9},
			at:         baseTime.Add(3 * time.Second),
			wantReject: RejectFireRate,
		},
		{
			name: "empty ammo",
			setup: func(r *Room) {
				r.Players["p1"].Ammo = 0
			},
			claim:      protocol.ShotClaimMsg{ShooterID: "p1", TargetID: "p2", WeaponID: "pistol", ClientTimestampNs: baseTime.Add(3 * time.Second).UnixNano(), Confidence: 0.9},
			at:         baseTime.Add(3 * time.Second),
			wantReject: RejectAmmoOrReload,
		},
		{
			name: "friendly fire blocked in teams mode",
			setup: func(r *Room) {
				r.Mode = "teams"
				r.Players["p1"].Team = "blue"
				r.Players["p2"].Team = "blue"
			},
			claim:      protocol.ShotClaimMsg{ShooterID: "p1", TargetID: "p2", WeaponID: "pistol", ClientTimestampNs: baseTime.Add(3 * time.Second).UnixNano(), Confidence: 0.9},
			at:         baseTime.Add(3 * time.Second),
			wantReject: RejectFriendlyFire,
		},
		{
			name: "target spawn protected",
			claim: protocol.ShotClaimMsg{ShooterID: "p1", TargetID: "p2", WeaponID: "pistol", ClientTimestampNs: baseTime.Add(500 * time.Millisecond).UnixNano(), Confidence: 0.9},
			at:    baseTime.Add(500 * time.Millisecond),
			wantReject: RejectTargetDeadOrProtected,
		},
		{
			name:       "stale timestamp outside 250ms lag window",
			claim:      protocol.ShotClaimMsg{ShooterID: "p1", TargetID: "p2", WeaponID: "pistol", ClientTimestampNs: baseTime.Add(2 * time.Second).UnixNano(), Confidence: 0.9},
			at:         baseTime.Add(3 * time.Second),
			wantReject: RejectStaleOrFutureTime,
		},
		{
			name: "out of range > 30m",
			setup: func(r *Room) {
				r.Players["p2"].PosZ = 45.0
			},
			claim:      protocol.ShotClaimMsg{ShooterID: "p1", TargetID: "p2", WeaponID: "pistol", ClientTimestampNs: baseTime.Add(3 * time.Second).UnixNano(), Confidence: 0.9},
			at:         baseTime.Add(3 * time.Second),
			wantReject: RejectOutOfRange,
		},
		{
			name:       "low confidence",
			claim:      protocol.ShotClaimMsg{ShooterID: "p1", TargetID: "p2", WeaponID: "pistol", ClientTimestampNs: baseTime.Add(3 * time.Second).UnixNano(), Confidence: 0.3},
			at:         baseTime.Add(3 * time.Second),
			wantReject: RejectLowConfidence,
		},
		{
			name: "implausible headshot streak",
			setup: func(r *Room) {
				r.Players["p1"].HeadshotStreak = MaxHeadshotStreak - 1
			},
			claim:      protocol.ShotClaimMsg{ShooterID: "p1", TargetID: "p2", HitZone: 1, WeaponID: "pistol", ClientTimestampNs: baseTime.Add(3 * time.Second).UnixNano(), Confidence: 0.9},
			at:         baseTime.Add(3 * time.Second),
			wantReject: RejectHeadshotStreak,
		},
	}

	for _, tc := range tests {
		t.Run(tc.name, func(t *testing.T) {
			r := NewRoom("m1", "ffa", time.Minute, testWeapons())
			r.AddPlayer("p1", "none", "pistol", nil, baseTime)
			r.AddPlayer("p2", "none", "pistol", nil, baseTime)
			r.Players["p2"].PosZ = 5.0
			if tc.setup != nil {
				tc.setup(r)
			}

			_, reason := r.ValidateAndApplyShot(tc.claim, tc.at)
			if reason != tc.wantReject {
				t.Fatalf("got reject=%q, want %q", reason, tc.wantReject)
			}
		})
	}
}
