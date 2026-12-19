package bot

import "github.com/lightwars/lightwars/match-server/internal/proto"

type Behaviour uint8

const (
	Honest Behaviour = iota
	Sloppy
	Cheater
)

type Bot struct {
	Slot       uint8
	Kind       Behaviour
	ShotSeq    uint32
	LastFireMs int64
}

func (b *Bot) NextShot(nowMs int64, targetSlot uint8) (proto.ShotClaim, bool) {
	interval := int64(250)
	if b.Kind == Cheater {
		interval = 10 // intentional fire-rate cheat
	}
	if nowMs-b.LastFireMs < interval {
		return proto.ShotClaim{}, false
	}
	b.LastFireMs = nowMs
	b.ShotSeq++

	distCm := uint16(450)
	zone := uint8(1)
	if b.Kind == Cheater {
		distCm = 6000 // intentional out-of-range cheat
		zone = 2
	}
	return proto.ShotClaim{
		ShotSeq:         b.ShotSeq,
		WeaponIdx:       0,
		TargetID:        targetSlot,
		HitZone:         zone,
		ConfidencePct:   90,
		DistanceCm:      distCm,
		ClientTimestamp: uint64(nowMs) * 1_000_000,
	}, true
}
