package room

import (
	"context"
	"math"
	"net"
	"sync"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/protocol"
)

const (
	TickRateHz            = 20
	TickInterval          = time.Second / TickRateHz // 50ms
	MaxEngagementRangeM   = 30.0
	LagWindowPastNs       = int64(250 * time.Millisecond)
	LagWindowFutureNs     = int64(50 * time.Millisecond)
	MaxHeadshotStreak     = 5
	SpawnProtectionDur    = 2 * time.Second
	RespawnDelayDur       = 3 * time.Second
	MinClaimConfidence    = float32(0.50)
	TrustFlagThreshold    = 0.40
)

type RejectReason string

const (
	RejectNone                  RejectReason = ""
	RejectUnknownPlayer         RejectReason = "unknown_player"
	RejectFireRate              RejectReason = "fire_rate"
	RejectAmmoOrReload          RejectReason = "ammo_or_reload"
	RejectFriendlyFire          RejectReason = "friendly_fire"
	RejectTargetDeadOrProtected RejectReason = "target_dead_or_protected"
	RejectStaleOrFutureTime     RejectReason = "timestamp_out_of_window"
	RejectOutOfRange            RejectReason = "out_of_range"
	RejectLowConfidence         RejectReason = "low_confidence"
	RejectHeadshotStreak        RejectReason = "implausible_headshot_streak"
)

type WeaponSpec struct {
	WeaponID   string
	Damage     int
	FireRateMs int
	MagSize    int
	ReloadMs   int
}

type PoseSample struct {
	TimestampNs int64
	X, Y, Z     float32
}

type Player struct {
	ID                  string
	Team                string
	Addr                *net.UDPAddr
	PosX, PosY, PosZ    float32
	PoseHistory         []PoseSample
	Health              int
	Shield              int
	Alive               bool
	RespawnAt           time.Time
	SpawnProtectedUntil time.Time
	WeaponID            string
	Ammo                int
	Reloading           bool
	ReloadUntil         time.Time
	LastShotAt          time.Time
	Kills               int
	Deaths              int
	ShotsFired          int
	ShotsHit            int
	HeadshotStreak      int
	TrustScore          float64
	Flagged             bool
}

func (p *Player) Accuracy() float64 {
	if p.ShotsFired <= 0 {
		return 0
	}
	return float64(p.ShotsHit) / float64(p.ShotsFired)
}

type Room struct {
	ID           string
	Mode         string // "ffa" or "teams"
	FriendlyFire bool
	Weapons      map[string]WeaponSpec
	Players      map[string]*Player
	CmdCh        chan func(*Room)
	StartedAt    time.Time
	Duration     time.Duration
	Ended        bool

	mu          sync.Mutex
	LastTickDur time.Duration
}

func NewRoom(id, mode string, duration time.Duration, weapons map[string]WeaponSpec) *Room {
	return &Room{
		ID:        id,
		Mode:      mode,
		Weapons:   weapons,
		Players:   make(map[string]*Player, 8),
		CmdCh:     make(chan func(*Room), 128),
		StartedAt: time.Now(),
		Duration:  duration,
	}
}

func (r *Room) AddPlayer(id, team, defaultWeapon string, addr *net.UDPAddr, now time.Time) {
	spec, ok := r.Weapons[defaultWeapon]
	if !ok {
		spec = WeaponSpec{WeaponID: "pistol", Damage: 20, FireRateMs: 250, MagSize: 12, ReloadMs: 1200}
	}
	r.Players[id] = &Player{
		ID:                  id,
		Team:                team,
		Addr:                addr,
		Health:              100,
		Shield:              50,
		Alive:               true,
		SpawnProtectedUntil: now.Add(SpawnProtectionDur),
		WeaponID:            spec.WeaponID,
		Ammo:                spec.MagSize,
		TrustScore:          1.0,
		PoseHistory:         make([]PoseSample, 0, 16),
	}
}

func (r *Room) UpdatePlayerState(msg protocol.PlayerStateMsg, now time.Time) {
	p, ok := r.Players[msg.PlayerID]
	if !ok {
		return
	}
	p.PosX, p.PosY, p.PosZ = msg.PosX, msg.PosY, msg.PosZ
	if len(p.PoseHistory) >= 16 {
		copy(p.PoseHistory, p.PoseHistory[1:])
		p.PoseHistory = p.PoseHistory[:15]
	}
	p.PoseHistory = append(p.PoseHistory, PoseSample{
		TimestampNs: now.UnixNano(),
		X:           msg.PosX,
		Y:           msg.PosY,
		Z:           msg.PosZ,
	})
}

func (r *Room) ValidateAndApplyShot(claim protocol.ShotClaimMsg, now time.Time) (protocol.DamageEventMsg, RejectReason) {
	shooter, ok := r.Players[claim.ShooterID]
	if !ok {
		return protocol.DamageEventMsg{}, RejectUnknownPlayer
	}
	if !shooter.Alive {
		return protocol.DamageEventMsg{}, RejectTargetDeadOrProtected
	}

	spec, ok := r.Weapons[claim.WeaponID]
	if !ok {
		spec = r.Weapons[shooter.WeaponID]
	}

	if shooter.Reloading && now.Before(shooter.ReloadUntil) {
		penalizeTrust(shooter, 0.03)
		return protocol.DamageEventMsg{}, RejectAmmoOrReload
	}
	if shooter.Reloading && !now.Before(shooter.ReloadUntil) {
		shooter.Reloading = false
		shooter.Ammo = spec.MagSize
	}
	if shooter.Ammo <= 0 {
		penalizeTrust(shooter, 0.03)
		return protocol.DamageEventMsg{}, RejectAmmoOrReload
	}

	minInterval := time.Duration(spec.FireRateMs) * time.Millisecond
	if !shooter.LastShotAt.IsZero() && now.Sub(shooter.LastShotAt) < minInterval {
		penalizeTrust(shooter, 0.08)
		return protocol.DamageEventMsg{}, RejectFireRate
	}

	// Deduct ammo & update shot telemetry
	shooter.LastShotAt = now
	shooter.Ammo--
	shooter.ShotsFired++
	if shooter.Ammo == 0 {
		shooter.Reloading = true
		shooter.ReloadUntil = now.Add(time.Duration(spec.ReloadMs) * time.Millisecond)
	}

	// Lag-tolerant timestamp window
	nowNs := now.UnixNano()
	if claim.ClientTimestampNs < nowNs-LagWindowPastNs || claim.ClientTimestampNs > nowNs+LagWindowFutureNs {
		penalizeTrust(shooter, 0.05)
		return protocol.DamageEventMsg{}, RejectStaleOrFutureTime
	}

	if claim.Confidence < MinClaimConfidence {
		return protocol.DamageEventMsg{}, RejectLowConfidence
	}

	target, ok := r.Players[claim.TargetID]
	if !ok {
		return protocol.DamageEventMsg{}, RejectUnknownPlayer
	}
	if r.Mode == "teams" && !r.FriendlyFire && shooter.Team != "none" && shooter.Team == target.Team {
		return protocol.DamageEventMsg{}, RejectFriendlyFire
	}
	if !target.Alive || now.Before(target.SpawnProtectedUntil) {
		return protocol.DamageEventMsg{}, RejectTargetDeadOrProtected
	}

	// Lag-compensated range check
	tx, ty, tz := target.poseAtOrLatest(claim.ClientTimestampNs)
	dist := dist3(shooter.PosX, shooter.PosY, shooter.PosZ, tx, ty, tz)
	if dist > MaxEngagementRangeM {
		penalizeTrust(shooter, 0.10)
		return protocol.DamageEventMsg{}, RejectOutOfRange
	}

	// Headshot streak anti-cheat
	if claim.HitZone == 1 {
		shooter.HeadshotStreak++
		if shooter.HeadshotStreak >= MaxHeadshotStreak {
			penalizeTrust(shooter, 0.25)
			return protocol.DamageEventMsg{}, RejectHeadshotStreak
		}
	} else {
		shooter.HeadshotStreak = 0
	}

	shooter.ShotsHit++
	dmg := spec.Damage
	if claim.HitZone == 1 {
		dmg = int(math.Round(float64(dmg) * 1.5))
	} else if claim.HitZone == 2 {
		dmg = int(math.Round(float64(dmg) * 2.5))
	}

	// Apply damage: shield first, overflow to HP
	rem := dmg
	if target.Shield > 0 {
		abs := min(target.Shield, rem)
		target.Shield -= abs
		rem -= abs
	}
	target.Health = max(0, target.Health-rem)
	killed := target.Health == 0
	if killed {
		target.Alive = false
		target.Deaths++
		target.RespawnAt = now.Add(RespawnDelayDur)
		shooter.Kills++
	}

	return protocol.DamageEventMsg{
		ShooterID:       shooter.ID,
		TargetID:        target.ID,
		HitZone:         claim.HitZone,
		Damage:          uint16(dmg),
		RemainingHP:     uint16(target.Health),
		RemainingShield: uint16(target.Shield),
		Killed:          killed,
	}, RejectNone
}

func (r *Room) StepTick(now time.Time) {
	for _, p := range r.Players {
		if !p.Alive && !p.RespawnAt.IsZero() && !now.Before(p.RespawnAt) {
			p.Alive = true
			p.Health = 100
			p.Shield = 50
			p.SpawnProtectedUntil = now.Add(SpawnProtectionDur)
			p.RespawnAt = time.Time{}
		}
		if p.Reloading && !now.Before(p.ReloadUntil) {
			if spec, ok := r.Weapons[p.WeaponID]; ok {
				p.Ammo = spec.MagSize
			}
			p.Reloading = false
		}
	}
}

// Run executes the isolated 20 Hz goroutine-per-room tick loop until ctx cancellation or match end.
func (r *Room) Run(ctx context.Context, onEnd func(*Room)) {
	ticker := time.NewTicker(TickInterval)
	defer ticker.Stop()

	for {
		select {
		case <-ctx.Done():
			return
		case cmd := <-r.CmdCh:
			cmd(r)
		case now := <-ticker.C:
			t0 := time.Now()
		drain:
			for {
				select {
				case cmd := <-r.CmdCh:
					cmd(r)
				default:
					break drain
				}
			}
			r.StepTick(now)
			if r.Duration > 0 && now.Sub(r.StartedAt) >= r.Duration && !r.Ended {
				r.Ended = true
				if onEnd != nil {
					onEnd(r)
				}
				return
			}
			r.mu.Lock()
			r.LastTickDur = time.Since(t0)
			r.mu.Unlock()
		}
	}
}

func (p *Player) poseAtOrLatest(tsNs int64) (float32, float32, float32) {
	if len(p.PoseHistory) == 0 {
		return p.PosX, p.PosY, p.PosZ
	}
	best := p.PoseHistory[len(p.PoseHistory)-1]
	bestDiff := abs64(best.TimestampNs - tsNs)
	for _, s := range p.PoseHistory {
		d := abs64(s.TimestampNs - tsNs)
		if d < bestDiff {
			bestDiff = d
			best = s
		}
	}
	return best.X, best.Y, best.Z
}

func penalizeTrust(p *Player, delta float64) {
	p.TrustScore = math.Max(0, p.TrustScore-delta)
	if p.TrustScore < TrustFlagThreshold {
		p.Flagged = true
	}
}

func dist3(x1, y1, z1, x2, y2, z2 float32) float64 {
	dx, dy, dz := float64(x1-x2), float64(y1-y2), float64(z1-z2)
	return math.Sqrt(dx*dx + dy*dy + dz*dz)
}

func abs64(v int64) int64 {
	if v < 0 {
		return -v
	}
	return v
}
