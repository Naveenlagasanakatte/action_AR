package session

import (
	"crypto/rand"
	"encoding/binary"
	"net/netip"
	"sync"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/clocksync"
	"github.com/lightwars/lightwars/match-server/internal/transport"
)

const (
	IdleTimeoutSec       = 5
	MaxNatMigrationsMin  = 3
	DefaultSessionPPS    = 60.0
	DefaultSessionBurst  = 30.0
)

type Session struct {
	ID            uint64
	UserID        string
	MatchID       string
	PlayerSlot    uint8
	Addr          netip.AddrPort
	LastSeen      time.Time
	AckWin        transport.AckWindow
	Reliable      transport.ReliableQueue
	Clock         clocksync.Estimator
	PktTokens     float64
	LastTokenTime time.Time
	NatMigrations int
	NatWindowAt   time.Time
}

type Manager struct {
	mu          sync.RWMutex
	byID        map[uint64]*Session
	byUser      map[string]uint64
	maxSessions int
}

func NewManager(maxSessions int) *Manager {
	return &Manager{
		byID:        make(map[uint64]*Session, 256),
		byUser:      make(map[string]uint64, 256),
		maxSessions: maxSessions,
	}
}

func (m *Manager) Create(userID, matchID string, slot uint8, addr netip.AddrPort, now time.Time) (*Session, bool) {
	m.mu.Lock()
	defer m.mu.Unlock()
	if len(m.byID) >= m.maxSessions {
		return nil, false
	}
	if oldID, ok := m.byUser[userID]; ok {
		delete(m.byID, oldID)
	}
	var b [8]byte
	_, _ = rand.Read(b[:])
	sid := binary.LittleEndian.Uint64(b[:])
	if sid == 0 {
		sid = 1
	}
	s := &Session{
		ID:            sid,
		UserID:        userID,
		MatchID:       matchID,
		PlayerSlot:    slot,
		Addr:          addr,
		LastSeen:      now,
		PktTokens:     DefaultSessionBurst,
		LastTokenTime: now,
		NatWindowAt:   now,
	}
	m.byID[sid] = s
	m.byUser[userID] = sid
	return s, true
}

func (m *Manager) Get(sid uint64) (*Session, bool) {
	m.mu.RLock()
	defer m.mu.RUnlock()
	s, ok := m.byID[sid]
	return s, ok
}

func (s *Session) AllowPacket(now time.Time) bool {
	elapsed := now.Sub(s.LastTokenTime).Seconds()
	s.LastTokenTime = now
	s.PktTokens = min(DefaultSessionBurst, s.PktTokens+elapsed*DefaultSessionPPS)
	if s.PktTokens < 1.0 {
		return false
	}
	s.PktTokens -= 1.0
	return true
}

func (s *Session) CanMigrateNAT(newAddr netip.AddrPort, now time.Time) bool {
	if now.Sub(s.NatWindowAt) >= time.Minute {
		s.NatWindowAt = now
		s.NatMigrations = 0
	}
	if s.NatMigrations >= MaxNatMigrationsMin {
		return false
	}
	s.NatMigrations++
	s.Addr = newAddr
	return true
}
