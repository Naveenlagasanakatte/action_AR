package anticheat

type ReasonCode uint8

const (
	ReasonNone ReasonCode = iota
	ReasonStaleClaim
	ReasonFutureClaim
	ReasonDuplicateShot
	ReasonFireRateExceeded
	ReasonAmmoEmpty
	ReasonReloading
	ReasonWeaponNotEquipped
	ReasonShooterDead
	ReasonTargetDead
	ReasonTargetProtected
	ReasonFriendlyFire
	ReasonSelfHit
	ReasonTargetNotInMatch
	ReasonOutOfRange
	ReasonLowConfidence
	ReasonPoseMismatch
	ReasonHeadshotStreak
	ReasonAccuracyOutlier
	ReasonRateLimited
	ReasonBadPacket
)

type ClaimClass uint8

const (
	ClassBenign ClaimClass = iota
	ClassSuspicious
	ClassCheat
)

const (
	AckAccepted     uint8 = 0
	AckMissed       uint8 = 1
	AckRejected     uint8 = 2
	AckThrottled    uint8 = 3
	AckFriendlyFire uint8 = 4
)

type RuleMeta struct {
	Name         string
	Class        ClaimClass
	TrustPenalty int
	AckResult    uint8
}

var Rules = map[ReasonCode]RuleMeta{
	ReasonNone:              {"None", ClassBenign, 0, AckAccepted},
	ReasonStaleClaim:        {"StaleClaim", ClassBenign, 0, AckMissed},
	ReasonFutureClaim:       {"FutureClaim", ClassSuspicious, 2, AckRejected},
	ReasonDuplicateShot:     {"DuplicateShot", ClassCheat, 3, AckRejected},
	ReasonFireRateExceeded:  {"FireRateExceeded", ClassCheat, 3, AckThrottled},
	ReasonAmmoEmpty:         {"AmmoEmpty", ClassBenign, 1, AckRejected},
	ReasonReloading:         {"Reloading", ClassBenign, 2, AckRejected},
	ReasonWeaponNotEquipped: {"WeaponNotEquipped", ClassCheat, 10, AckRejected},
	ReasonShooterDead:       {"ShooterDead", ClassBenign, 0, AckRejected},
	ReasonTargetDead:        {"TargetDead", ClassBenign, 0, AckMissed},
	ReasonTargetProtected:   {"TargetProtected", ClassBenign, 0, AckMissed},
	ReasonFriendlyFire:      {"FriendlyFire", ClassBenign, 0, AckFriendlyFire},
	ReasonSelfHit:           {"SelfHit", ClassCheat, 10, AckRejected},
	ReasonTargetNotInMatch:  {"TargetNotInMatch", ClassCheat, 5, AckMissed},
	ReasonOutOfRange:        {"OutOfRange", ClassSuspicious, 3, AckMissed},
	ReasonLowConfidence:     {"LowConfidence", ClassBenign, 2, AckMissed},
	ReasonPoseMismatch:      {"PoseMismatch", ClassSuspicious, 1, AckAccepted},
	ReasonHeadshotStreak:    {"HeadshotStreak", ClassSuspicious, 2, AckAccepted},
	ReasonAccuracyOutlier:   {"AccuracyOutlier", ClassSuspicious, 5, AckAccepted},
	ReasonRateLimited:       {"RateLimited", ClassSuspicious, 1, AckThrottled},
	ReasonBadPacket:         {"BadPacket", ClassCheat, 5, AckRejected},
}

type TrustTracker struct {
	Score              int
	Flagged            bool
	ShadowMode         bool
	ShouldKick         bool
	RateExceedCount10s int
	HeadshotStreak     int
	Last20Total        int
	Last20HeadsFar     int
	CleanPlayAccumMs   int64
}

func NewTrustTracker() TrustTracker {
	return TrustTracker{Score: 100}
}

func (t *TrustTracker) ApplyPenalty(code ReasonCode, flagThresh, shadowThresh, kickThresh int) {
	meta := Rules[code]
	pen := meta.TrustPenalty
	if code == ReasonFireRateExceeded {
		t.RateExceedCount10s++
		if t.RateExceedCount10s >= 3 {
			pen = 10
		}
	}
	t.Score -= pen
	if t.Score < 0 {
		t.Score = 0
	}
	if t.Score < flagThresh {
		t.Flagged = true
	}
	if t.Score < shadowThresh {
		t.ShadowMode = true
	}
	if t.Score < kickThresh {
		t.ShouldKick = true
	}
}

func (t *TrustTracker) TickCleanPlay(dtMs int64, flagThresh, shadowThresh int) {
	t.CleanPlayAccumMs += dtMs
	if t.CleanPlayAccumMs >= 30_000 {
		t.CleanPlayAccumMs -= 30_000
		if t.Score < 100 {
			t.Score++
		}
		if t.Score >= shadowThresh {
			t.ShadowMode = false
		}
		if t.Score >= flagThresh {
			t.Flagged = false
		}
	}
}
