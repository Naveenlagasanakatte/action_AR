package sim

import (
	"math"
	"math/rand"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/anticheat"
	"github.com/lightwars/lightwars/match-server/internal/config"
	"github.com/lightwars/lightwars/match-server/internal/proto"
	"github.com/lightwars/lightwars/match-server/internal/weapons"
)

type Clock interface {
	Now() time.Time
}

type MatchPhase uint8

const (
	PhaseWaiting   MatchPhase = 0
	PhaseCountdown MatchPhase = 1
	PhasePlaying   MatchPhase = 2
	PhaseEnded     MatchPhase = 3
	PhaseClosed    MatchPhase = 4
)

// Existing authoritative phase durations (ms).
const (
	WaitingTimeoutMs int64 = 90_000
	CountdownMs      int64 = 10_000
	EndedLingerMs    int64 = 15_000
)

type DamageResolver interface {
	ResolveDamage(baseDamage int, hitZone uint8) int
}

type DirectHitResolver struct{}

func (DirectHitResolver) ResolveDamage(baseDamage int, hitZone uint8) int {
	if hitZone == 2 {
		return int(math.Floor(float64(baseDamage) * 1.5))
	}
	return baseDamage
}

const HistoryRingLen = 32 // >= 1.6s at 20 Hz

type PlayerHistSnap struct {
	TimeMs           int64
	Alive            bool
	Protected        bool
	PosX, PosY, PosZ int16
	HasPose          bool
}

type PlayerState struct {
	Slot                    uint8
	UserID                  string
	Team                    string
	Connected               bool
	DisconnectedAtMs        int64
	LastJoinMs              int64
	Loadout                 [3]uint8
	LoadoutCount            int
	EquippedWeapon          uint8
	SwitchUntilMs           int64
	Ammo                    [8]uint16
	ReloadingUntilMs        int64
	LastShotClaimMs         int64
	LastShotSeq             uint32
	HasShot                 bool
	HP                      int
	Shield                  int
	Alive                   bool
	LastDamageMs            int64
	RespawnAtMs             int64
	ProtectUntilMs          int64
	PosX, PosY, PosZ        int16
	HasPose                 bool
	Kills                   int
	Deaths                  int
	ShotsFired              int
	ShotsHit                int
	TacticalItem            uint8
	TacticalCharges         uint8
	TacticalCooldownUntilMs int64
	Trust                   anticheat.TrustTracker
	Hist                    [HistoryRingLen]PlayerHistSnap
	HistHead                int
	HistCount               int
}

type RoomState struct {
	MatchID         string
	Mode            string
	ExpectedPlayers int
	Phase           MatchPhase
	PhaseStartMs    int64
	PlayStartMs     int64
	EndedAtMs       int64
	Transitions     uint32
	phaseClockInit  bool
	playClockInit   bool
	WinnerTeam      string
	Players         [8]PlayerState
	PlayerCount     int
	Cfg             config.Config
	Resolver        DamageResolver
	RNG             *rand.Rand
}

type OutEvent struct {
	Kind          proto.MsgType
	ShotAck       proto.ShotAck
	DamageEvent   proto.DamageEvent
	Respawn       proto.Respawn
	TacticalEvent proto.TacticalEvent
	TargetSlot    uint8
}

// NewRoomState creates a room whose phase clock anchors on its first StepTick.
// Server callers with an authoritative clock should prefer NewRoomStateAt.
func NewRoomState(matchID, mode string, expected int, cfg config.Config, seed int64) *RoomState {
	return &RoomState{
		MatchID:         matchID,
		Mode:            mode,
		ExpectedPlayers: expected,
		Phase:           PhaseWaiting,
		Cfg:             cfg,
		Resolver:        DirectHitResolver{},
		RNG:             rand.New(rand.NewSource(seed)),
	}
}

// NewRoomStateAt creates a room anchored deterministically to createdMs.
func NewRoomStateAt(matchID, mode string, expected int, cfg config.Config, seed int64, createdMs int64) *RoomState {
	r := NewRoomState(matchID, mode, expected, cfg, seed)
	r.PhaseStartMs = createdMs
	r.phaseClockInit = true
	return r
}

func (r *RoomState) AddOrReconnectPlayer(userID, team string, lo []uint8, nowMs int64) uint8 {
	for i := 0; i < r.PlayerCount; i++ {
		if r.Players[i].UserID == userID {
			r.Players[i].Connected = true
			r.Players[i].DisconnectedAtMs = 0
			r.Players[i].LastJoinMs = nowMs
			return r.Players[i].Slot
		}
	}
	if r.PlayerCount >= 8 {
		return 0
	}
	slot := uint8(r.PlayerCount + 1)
	p := &r.Players[r.PlayerCount]
	r.PlayerCount++
	p.Slot = slot
	p.UserID = userID
	p.Team = team
	p.Connected = true
	p.DisconnectedAtMs = 0
	p.LastJoinMs = nowMs
	p.HP = 100
	p.Shield = 50
	p.Alive = true
	p.TacticalItem = 0
	p.TacticalCharges = 3
	p.Trust = anticheat.NewTrustTracker()
	p.LoadoutCount = min(3, len(lo))
	for i := 0; i < p.LoadoutCount; i++ {
		p.Loadout[i] = lo[i]
		if spec, ok := weapons.ByIndex(lo[i]); ok {
			p.Ammo[lo[i]] = uint16(spec.MagSize)
		}
	}
	if p.LoadoutCount > 0 {
		p.EquippedWeapon = p.Loadout[0]
	}
	return slot
}

func (r *RoomState) StepTick(nowMs int64, dtMs int64, events []OutEvent) []OutEvent {
	// Anchor uninitialized phase/play clocks to the authoritative tick timestamp
	// so zero is never treated as an implicit epoch start.
	if !r.phaseClockInit {
		r.PhaseStartMs = nowMs
		r.phaseClockInit = true
	}
	if r.Phase == PhasePlaying && !r.playClockInit {
		r.PlayStartMs = nowMs
		r.playClockInit = true
	}

	// Deterministic lifecycle transitions
	switch r.Phase {
	case PhaseWaiting:
		allJoined := r.ExpectedPlayers > 0 && r.PlayerCount >= r.ExpectedPlayers
		timedOut := (nowMs - r.PhaseStartMs) >= WaitingTimeoutMs
		if allJoined || timedOut {
			r.transitionTo(PhaseCountdown, nowMs)
		}
	case PhaseCountdown:
		if (nowMs - r.PhaseStartMs) >= CountdownMs {
			r.transitionTo(PhasePlaying, nowMs)
			r.PlayStartMs = nowMs
			r.playClockInit = true
		}
	case PhasePlaying:
		if (nowMs - r.PlayStartMs) >= int64(r.Cfg.MatchDurationSec)*1000 {
			r.finishMatch(nowMs)
		}
	case PhaseEnded:
		if (nowMs - r.PhaseStartMs) >= EndedLingerMs {
			r.transitionTo(PhaseClosed, nowMs)
		}
	}

	// Per-player regen, reload, respawn, and history snapshot
	for i := 0; i < r.PlayerCount; i++ {
		p := &r.Players[i]
		if p.ReloadingUntilMs > 0 && nowMs >= p.ReloadingUntilMs {
			if spec, ok := weapons.ByIndex(p.EquippedWeapon); ok {
				p.Ammo[p.EquippedWeapon] = uint16(spec.MagSize)
			}
			p.ReloadingUntilMs = 0
		}
		if !p.Alive && p.RespawnAtMs > 0 && nowMs >= p.RespawnAtMs {
			p.Alive = true
			p.HP = 100
			p.Shield = 50
			p.RespawnAtMs = 0
			p.ProtectUntilMs = nowMs + int64(r.Cfg.SpawnProtectionMs)
			events = append(events, OutEvent{Kind: proto.MsgRespawn, Respawn: proto.Respawn{PlayerID: p.Slot, SpawnProtectionMs: uint16(r.Cfg.SpawnProtectionMs)}})
		}
		if p.Alive && (nowMs-p.LastDamageMs) >= 4000 && p.Shield < 50 {
			p.Shield = min(50, p.Shield+int(math.Round(8.0*(float64(dtMs)/1000.0))))
		}
		p.Trust.TickCleanPlay(dtMs, r.Cfg.TrustFlagThreshold, r.Cfg.TrustShadowThresh)

		p.Hist[p.HistHead] = PlayerHistSnap{
			TimeMs:    nowMs,
			Alive:     p.Alive,
			Protected: nowMs < p.ProtectUntilMs,
			PosX:      p.PosX,
			PosY:      p.PosY,
			PosZ:      p.PosZ,
			HasPose:   p.HasPose,
		}
		p.HistHead = (p.HistHead + 1) % HistoryRingLen
		if p.HistCount < HistoryRingLen {
			p.HistCount++
		}
	}
	return events
}

func (r *RoomState) HandleShotClaim(shooterSlot uint8, claim proto.ShotClaim, claimServerMs int64, nowMs int64, events []OutEvent) ([]OutEvent, anticheat.ReasonCode) {
	sh := r.findBySlot(shooterSlot)
	if sh == nil {
		return events, anticheat.ReasonTargetNotInMatch
	}

	// Step 2: Claim time window [-50ms .. maxRewind]
	ageMs := nowMs - claimServerMs
	if ageMs < -int64(r.Cfg.FutureClampMs) {
		sh.Trust.ApplyPenalty(anticheat.ReasonFutureClaim, r.Cfg.TrustFlagThreshold, r.Cfg.TrustShadowThresh, r.Cfg.TrustKickThresh)
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckRejected}}), anticheat.ReasonFutureClaim
	}
	if ageMs < 0 {
		claimServerMs = nowMs // clamp slight future clock error
	} else if ageMs > int64(r.Cfg.MaxRewindMs) {
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckMissed}}), anticheat.ReasonStaleClaim
	}

	// Step 3: Duplicate shotSeq
	if sh.HasShot && claim.ShotSeq <= sh.LastShotSeq {
		sh.Trust.ApplyPenalty(anticheat.ReasonDuplicateShot, r.Cfg.TrustFlagThreshold, r.Cfg.TrustShadowThresh, r.Cfg.TrustKickThresh)
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckRejected}}), anticheat.ReasonDuplicateShot
	}

	// Step 4: Shooter state at claim time
	if r.Phase != PhasePlaying || !sh.Alive || !sh.Connected || nowMs < sh.SwitchUntilMs {
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckRejected}}), anticheat.ReasonShooterDead
	}
	if claim.WeaponIdx != sh.EquippedWeapon {
		sh.Trust.ApplyPenalty(anticheat.ReasonWeaponNotEquipped, r.Cfg.TrustFlagThreshold, r.Cfg.TrustShadowThresh, r.Cfg.TrustKickThresh)
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckRejected}}), anticheat.ReasonWeaponNotEquipped
	}
	spec, ok := weapons.ByIndex(claim.WeaponIdx)
	if !ok {
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckRejected}}), anticheat.ReasonWeaponNotEquipped
	}

	// Step 5: Fire interval
	if sh.HasShot && (claimServerMs-sh.LastShotClaimMs) < int64(spec.FireRateMs-2) {
		sh.Trust.ApplyPenalty(anticheat.ReasonFireRateExceeded, r.Cfg.TrustFlagThreshold, r.Cfg.TrustShadowThresh, r.Cfg.TrustKickThresh)
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckThrottled}}), anticheat.ReasonFireRateExceeded
	}

	// Step 6: Ammo & reload
	if sh.ReloadingUntilMs > 0 && claimServerMs < sh.ReloadingUntilMs-30 {
		sh.Trust.ApplyPenalty(anticheat.ReasonReloading, r.Cfg.TrustFlagThreshold, r.Cfg.TrustShadowThresh, r.Cfg.TrustKickThresh)
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckRejected}}), anticheat.ReasonReloading
	}
	if sh.Ammo[claim.WeaponIdx] == 0 {
		sh.Trust.ApplyPenalty(anticheat.ReasonAmmoEmpty, r.Cfg.TrustFlagThreshold, r.Cfg.TrustShadowThresh, r.Cfg.TrustKickThresh)
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckRejected}}), anticheat.ReasonAmmoEmpty
	}

	// Consume ammo & record shot-level state
	sh.HasShot = true
	sh.LastShotSeq = claim.ShotSeq
	sh.LastShotClaimMs = claimServerMs
	sh.Ammo[claim.WeaponIdx]--
	sh.ShotsFired++
	if sh.Ammo[claim.WeaponIdx] == 0 {
		sh.ReloadingUntilMs = nowMs + int64(spec.ReloadMs)
	}

	if claim.TargetID == 0 || sh.Trust.ShadowMode {
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckMissed, RemainingAmmo: sh.Ammo[claim.WeaponIdx]}}), anticheat.ReasonNone
	}
	if claim.TargetID == shooterSlot {
		sh.Trust.ApplyPenalty(anticheat.ReasonSelfHit, r.Cfg.TrustFlagThreshold, r.Cfg.TrustShadowThresh, r.Cfg.TrustKickThresh)
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckRejected}}), anticheat.ReasonSelfHit
	}

	tg := r.findBySlot(claim.TargetID)
	if tg == nil {
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckMissed}}), anticheat.ReasonTargetNotInMatch
	}
	if r.Mode == "teams" && sh.Team != "none" && sh.Team == tg.Team {
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckFriendlyFire}}), anticheat.ReasonFriendlyFire
	}

	// Step 7: Target state at claim time
	tgHist := tg.stateAt(claimServerMs)
	if !tgHist.Alive {
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckMissed}}), anticheat.ReasonTargetDead
	}
	if tgHist.Protected {
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckMissed}}), anticheat.ReasonTargetProtected
	}

	// Step 8: Distance bounds
	distM := float64(claim.DistanceCm) / 100.0
	if distM < r.Cfg.MinRangeM || distM > r.Cfg.MaxEffectiveRangeM*1.1 {
		sh.Trust.ApplyPenalty(anticheat.ReasonOutOfRange, r.Cfg.TrustFlagThreshold, r.Cfg.TrustShadowThresh, r.Cfg.TrustKickThresh)
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckMissed}}), anticheat.ReasonOutOfRange
	}

	// Step 9: Confidence
	if claim.ConfidencePct < r.Cfg.MinConfidencePct {
		sh.Trust.ApplyPenalty(anticheat.ReasonLowConfidence, r.Cfg.TrustFlagThreshold, r.Cfg.TrustShadowThresh, r.Cfg.TrustKickThresh)
		return append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckMissed}}), anticheat.ReasonLowConfidence
	}

	// Step 11: Headshot streak downgrade
	zone := claim.HitZone
	if zone == 2 {
		sh.Trust.HeadshotStreak++
		if sh.Trust.HeadshotStreak > 5 {
			zone = 1
			sh.Trust.ApplyPenalty(anticheat.ReasonHeadshotStreak, r.Cfg.TrustFlagThreshold, r.Cfg.TrustShadowThresh, r.Cfg.TrustKickThresh)
		}
	} else {
		sh.Trust.HeadshotStreak = 0
	}

	// Step 12: Apply damage
	sh.ShotsHit++
	dmg := r.Resolver.ResolveDamage(spec.Damage, zone)
	rem := dmg
	if tg.Shield > 0 {
		abs := min(tg.Shield, rem)
		tg.Shield -= abs
		rem -= abs
	}
	tg.HP = max(0, tg.HP-rem)
	tg.LastDamageMs = nowMs
	var killed uint8
	if tg.HP == 0 && tg.Alive {
		tg.Alive = false
		tg.Deaths++
		tg.RespawnAtMs = nowMs + int64(r.Cfg.RespawnDelayMs)
		sh.Kills++
		killed = 1
		if sh.Kills >= r.Cfg.KillLimit {
			r.finishMatch(nowMs)
		}
	}

	events = append(events, OutEvent{Kind: proto.MsgShotAck, TargetSlot: shooterSlot, ShotAck: proto.ShotAck{ShotSeq: claim.ShotSeq, Result: anticheat.AckAccepted, RemainingAmmo: sh.Ammo[claim.WeaponIdx]}})
	events = append(events, OutEvent{Kind: proto.MsgDamageEvent, DamageEvent: proto.DamageEvent{
		ShooterID: shooterSlot, TargetID: tg.Slot, HitZone: zone,
		Damage: uint16(dmg), RemainingHP: uint16(tg.HP), RemainingShield: uint16(tg.Shield), Killed: killed,
	}})
	return events, anticheat.ReasonNone
}

func (r *RoomState) transitionTo(next MatchPhase, nowMs int64) {
	if r.Phase == next {
		return
	}
	r.Phase = next
	r.PhaseStartMs = nowMs
	r.phaseClockInit = true
	r.Transitions++
}

func (r *RoomState) finishMatch(nowMs int64) {
	if r.Phase != PhasePlaying {
		return
	}
	r.EndedAtMs = nowMs
	r.WinnerTeam = r.computeWinnerTeam()
	r.transitionTo(PhaseEnded, nowMs)
}

// computeWinnerTeam computes the authoritative match winner once at match end.
// Team matches return "red", "blue", or "" (tie -> JSON null).
// FFA matches always return "" (JSON null) per approved backend contract.
func (r *RoomState) computeWinnerTeam() string {
	if r.Mode != "teams" {
		return ""
	}
	redKills := 0
	blueKills := 0
	for i := 0; i < r.PlayerCount; i++ {
		switch r.Players[i].Team {
		case "red":
			redKills += r.Players[i].Kills
		case "blue":
			blueKills += r.Players[i].Kills
		}
	}
	if redKills > blueKills {
		return "red"
	}
	if blueKills > redKills {
		return "blue"
	}
	return ""
}

// HandlePlayerState updates authoritative pose history hints from an active player.
// Clients cannot mutate HP, shield, ammo, team, score, or alive state via PlayerState.
func (r *RoomState) HandlePlayerState(slot uint8, ps proto.PlayerState, nowMs int64) bool {
	p := r.findBySlot(slot)
	if p == nil || !p.Alive || !p.Connected {
		return false
	}
	p.PosX = ps.PosX
	p.PosY = ps.PosY
	p.PosZ = ps.PosZ
	p.HasPose = true
	return true
}

// HandleEquip validates that weaponIdx is in the player's authoritative loadout
// before switching weapons and cancelling any in-progress reload.
func (r *RoomState) HandleEquip(slot uint8, weaponIdx uint8, nowMs int64) bool {
	p := r.findBySlot(slot)
	if p == nil || r.Phase != PhasePlaying || !p.Alive || !p.Connected {
		return false
	}
	allowed := false
	for i := 0; i < p.LoadoutCount; i++ {
		if p.Loadout[i] == weaponIdx {
			allowed = true
			break
		}
	}
	if !allowed || weaponIdx == p.EquippedWeapon {
		return false
	}
	p.EquippedWeapon = weaponIdx
	p.ReloadingUntilMs = 0
	p.SwitchUntilMs = nowMs + 250
	return true
}

// HandleReload starts an authoritative reload when the player is alive, not
// already reloading, and below magazine capacity.
func (r *RoomState) HandleReload(slot uint8, nowMs int64) bool {
	p := r.findBySlot(slot)
	if p == nil || r.Phase != PhasePlaying || !p.Alive || !p.Connected {
		return false
	}
	if p.ReloadingUntilMs > 0 {
		return false
	}
	spec, ok := weapons.ByIndex(p.EquippedWeapon)
	if !ok || p.Ammo[p.EquippedWeapon] >= uint16(spec.MagSize) {
		return false
	}
	p.ReloadingUntilMs = nowMs + int64(spec.ReloadMs)
	return true
}

// HandleRespawnRequest respawns a dead connected player only after the
// authoritative RespawnAtMs delay has elapsed.
func (r *RoomState) HandleRespawnRequest(slot uint8, nowMs int64, events []OutEvent) ([]OutEvent, bool) {
	p := r.findBySlot(slot)
	if p == nil || r.Phase != PhasePlaying || p.Alive || !p.Connected {
		return events, false
	}
	if p.RespawnAtMs <= 0 || nowMs < p.RespawnAtMs {
		return events, false
	}
	p.Alive = true
	p.HP = 100
	p.Shield = 50
	p.RespawnAtMs = 0
	p.ProtectUntilMs = nowMs + int64(r.Cfg.SpawnProtectionMs)
	events = append(events, OutEvent{
		Kind: proto.MsgRespawn,
		Respawn: proto.Respawn{
			PlayerID:          p.Slot,
			SpawnProtectionMs: uint16(r.Cfg.SpawnProtectionMs),
		},
	})
	return events, true
}

// HandleLeave marks a player disconnected while retaining their roster entry.
func (r *RoomState) HandleLeave(slot uint8, nowMs int64) bool {
	p := r.findBySlot(slot)
	if p == nil {
		return false
	}
	p.Connected = false
	if p.DisconnectedAtMs == 0 {
		p.DisconnectedAtMs = nowMs
	}
	return true
}

// BuildMatchState constructs a protocol v1 MatchState snapshot (zero allocations;
// Deaths is intentionally omitted in v1).
func (r *RoomState) BuildMatchState(nowMs int64) proto.MatchState {
	var remMs int64
	switch r.Phase {
	case PhaseWaiting:
		remMs = WaitingTimeoutMs - (nowMs - r.PhaseStartMs)
	case PhaseCountdown:
		remMs = CountdownMs - (nowMs - r.PhaseStartMs)
	case PhasePlaying:
		remMs = int64(r.Cfg.MatchDurationSec)*1000 - (nowMs - r.PlayStartMs)
	case PhaseEnded:
		remMs = EndedLingerMs - (nowMs - r.PhaseStartMs)
	}
	if remMs < 0 {
		remMs = 0
	}
	remSec := min(65535, int(remMs/1000))
	ms := proto.MatchState{
		Phase:        uint8(r.Phase),
		RemainingSec: uint16(remSec),
		PlayerCount:  uint8(min(8, r.PlayerCount)),
	}
	for i := 0; i < int(ms.PlayerCount); i++ {
		p := &r.Players[i]
		alive := uint8(0)
		if p.Alive {
			alive = 1
		}
		ms.Players[i] = proto.MatchPlayerSnap{
			Slot:   p.Slot,
			HP:     uint16(max(0, p.HP)),
			Shield: uint16(max(0, p.Shield)),
			Ammo:   p.Ammo[p.EquippedWeapon],
			Kills:  uint16(max(0, p.Kills)),
			Alive:  alive,
		}
	}
	return ms
}

// MarkPlayerDisconnected marks a player disconnected on idle timeout/leave
// while retaining their roster entry for match-result consistency.
// If cutoffMs > 0, players who reconnected strictly after cutoffMs are left connected.
func (r *RoomState) MarkPlayerDisconnected(userID string, nowMs int64, cutoffMs int64) bool {
	for i := 0; i < r.PlayerCount; i++ {
		p := &r.Players[i]
		if p.UserID == userID {
			if cutoffMs > 0 && p.LastJoinMs > cutoffMs {
				return false
			}
			p.Connected = false
			if p.DisconnectedAtMs == 0 {
				p.DisconnectedAtMs = nowMs
			}
			return true
		}
	}
	return false
}

func (r *RoomState) findBySlot(slot uint8) *PlayerState {
	for i := 0; i < r.PlayerCount; i++ {
		if r.Players[i].Slot == slot {
			return &r.Players[i]
		}
	}
	return nil
}

func (p *PlayerState) stateAt(targetMs int64) PlayerHistSnap {
	if p.HistCount == 0 {
		return PlayerHistSnap{Alive: p.Alive, Protected: false, PosX: p.PosX, PosY: p.PosY, PosZ: p.PosZ, HasPose: p.HasPose}
	}
	best := p.Hist[(p.HistHead-1+HistoryRingLen)%HistoryRingLen]
	bestDiff := abs64(best.TimeMs - targetMs)
	for i := 0; i < p.HistCount; i++ {
		idx := (p.HistHead - 1 - i + HistoryRingLen) % HistoryRingLen
		s := p.Hist[idx]
		d := abs64(s.TimeMs - targetMs)
		if d < bestDiff {
			bestDiff = d
			best = s
		}
	}
	return best
}

func abs64(v int64) int64 {
	if v < 0 {
		return -v
	}
	return v
}

// HandleTacticalUse validates ownership, charges, cooldown, alive state, and match phase
// before applying authoritative tactical item effects (0=emp_grenade, 1=rocket, 2=shield_boost).
func (r *RoomState) HandleTacticalUse(slot uint8, msg proto.TacticalUse, nowMs int64, events []OutEvent) []OutEvent {
	p := r.findBySlot(slot)
	if p == nil || r.Phase != PhasePlaying || !p.Alive || msg.TacticalIdx > 2 || msg.TacticalIdx != p.TacticalItem {
		return append(events, OutEvent{
			Kind:       proto.MsgTacticalEvent,
			TargetSlot: slot,
			TacticalEvent: proto.TacticalEvent{
				CasterSlot:  slot,
				TacticalIdx: msg.TacticalIdx,
				Result:      3, // Invalid
			},
		})
	}
	if p.TacticalCharges == 0 {
		return append(events, OutEvent{
			Kind:       proto.MsgTacticalEvent,
			TargetSlot: slot,
			TacticalEvent: proto.TacticalEvent{
				CasterSlot:  slot,
				TacticalIdx: msg.TacticalIdx,
				Result:      2, // NoCharge
			},
		})
	}
	if nowMs < p.TacticalCooldownUntilMs {
		rem := uint16(min(65535, int(p.TacticalCooldownUntilMs-nowMs)))
		return append(events, OutEvent{
			Kind:       proto.MsgTacticalEvent,
			TargetSlot: slot,
			TacticalEvent: proto.TacticalEvent{
				CasterSlot:  slot,
				TacticalIdx: msg.TacticalIdx,
				Result:      1, // Cooldown
				CooldownMs:  rem,
			},
		})
	}

	var cooldownMs uint16
	var magnitude uint16
	switch msg.TacticalIdx {
	case 0: // emp_grenade
		cooldownMs = 12000
		magnitude = 35
	case 1: // rocket
		cooldownMs = 15000
		magnitude = 75
	case 2: // shield_boost
		cooldownMs = 18000
		magnitude = 50
		p.Shield = min(100, p.Shield+int(magnitude))
	}

	p.TacticalCharges--
	p.TacticalCooldownUntilMs = nowMs + int64(cooldownMs)

	return append(events, OutEvent{
		Kind:       proto.MsgTacticalEvent,
		TargetSlot: slot,
		TacticalEvent: proto.TacticalEvent{
			CasterSlot:   slot,
			TacticalIdx:  msg.TacticalIdx,
			Result:       0, // Activated
			CooldownMs:   cooldownMs,
			Magnitude:    magnitude,
			AffectedSlot: slot,
		},
	})
}
