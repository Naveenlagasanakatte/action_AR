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
	IdleTimeoutSec      = 5
	MaxNatMigrationsMin = 3
	DefaultSessionPPS   = 60.0
	DefaultSessionBurst = 30.0
)

// Lock acquisition order across the match server:
//  1. roomsMu (main.go) — protects room map lookup/insert/delete only.
//  2. Manager.mu        — protects byID / byUser maps only.
//  3. Session.mu        — leaf lock guarding mutable fields on one Session.
//     Never perform network I/O, acquire Manager.mu/roomsMu, or block on
//     a room inbox while holding Session.mu.
//  4. room.Runner       — single-owner confinement for sim.RoomState.
type Session struct {
	// Immutable identity fields (safe to read without holding mu).
	ID         uint64
	UserID     string
	MatchID    string
	PlayerSlot uint8

	mu            sync.Mutex
	Addr          netip.AddrPort
	LastSeen      time.Time
	AckWin        transport.AckWindow
	Reliable      transport.ReliableQueue
	Clock         clocksync.Estimator
	LocalSeq      uint16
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
	s, _, ok := m.CreateReplacing(userID, matchID, slot, addr, now)
	return s, ok
}

// CreateReplacing atomically creates a session for userID, replacing any prior
// session for the same user while preserving NAT migration rate-limit state.
func (m *Manager) CreateReplacing(userID, matchID string, slot uint8, addr netip.AddrPort, now time.Time) (*Session, bool, bool) {
	m.mu.Lock()
	defer m.mu.Unlock()

	var (
		replaced    bool
		natMigs     int
		natWindowAt = now
	)
	if oldID, ok := m.byUser[userID]; ok {
		if oldSess, exists := m.byID[oldID]; exists {
			oldSess.mu.Lock()
			natMigs = oldSess.NatMigrations
			natWindowAt = oldSess.NatWindowAt
			oldSess.mu.Unlock()
			delete(m.byID, oldID)
			replaced = true
		}
	}
	if !replaced && len(m.byID) >= m.maxSessions {
		return nil, false, false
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
		NatMigrations: natMigs,
		NatWindowAt:   natWindowAt,
	}
	m.byID[sid] = s
	m.byUser[userID] = sid
	return s, replaced, true
}

func (m *Manager) Get(sid uint64) (*Session, bool) {
	m.mu.RLock()
	defer m.mu.RUnlock()
	s, ok := m.byID[sid]
	return s, ok
}

func (m *Manager) GetByUser(userID string) (*Session, bool) {
	m.mu.RLock()
	defer m.mu.RUnlock()
	sid, ok := m.byUser[userID]
	if !ok {
		return nil, false
	}
	s, ok := m.byID[sid]
	return s, ok
}

// Delete removes sid from byID and removes byUser only if it still points to sid.
func (m *Manager) Delete(sid uint64) (*Session, bool) {
	m.mu.Lock()
	defer m.mu.Unlock()
	s, ok := m.byID[sid]
	if !ok {
		return nil, false
	}
	delete(m.byID, sid)
	if cur, exists := m.byUser[s.UserID]; exists && cur == sid {
		delete(m.byUser, s.UserID)
	}
	return s, true
}

// ReapIdle removes sessions whose LastSeen is strictly older than timeout ago
// and returns them so callers can update room disconnect state.
func (m *Manager) ReapIdle(now time.Time, timeout time.Duration) []*Session {
	if timeout <= 0 {
		return nil
	}
	cutoff := now.Add(-timeout)
	var expired []*Session

	m.mu.Lock()
	defer m.mu.Unlock()
	for sid, s := range m.byID {
		s.mu.Lock()
		idle := s.LastSeen.Before(cutoff)
		s.mu.Unlock()
		if idle {
			delete(m.byID, sid)
			if cur, exists := m.byUser[s.UserID]; exists && cur == sid {
				delete(m.byUser, s.UserID)
			}
			expired = append(expired, s)
		}
	}
	return expired
}

func (m *Manager) ActiveCount() int {
	m.mu.RLock()
	defer m.mu.RUnlock()
	return len(m.byID)
}

// Snapshot returns a copy of currently tracked session pointers without holding Manager.mu.
func (m *Manager) Snapshot() []*Session {
	m.mu.RLock()
	defer m.mu.RUnlock()
	out := make([]*Session, 0, len(m.byID))
	for _, s := range m.byID {
		out = append(out, s)
	}
	return out
}

// SnapshotMatch returns sessions currently belonging to matchID.
func (m *Manager) SnapshotMatch(matchID string) []*Session {
	m.mu.RLock()
	defer m.mu.RUnlock()
	var out []*Session
	for _, s := range m.byID {
		if s.MatchID == matchID {
			out = append(out, s)
		}
	}
	return out
}

func (s *Session) AllowPacket(now time.Time) bool {
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.allowPacketLocked(now)
}

func (s *Session) allowPacketLocked(now time.Time) bool {
	elapsed := now.Sub(s.LastTokenTime).Seconds()
	if elapsed < 0 {
		elapsed = 0
	}
	s.LastTokenTime = now
	s.PktTokens = min(DefaultSessionBurst, s.PktTokens+elapsed*DefaultSessionPPS)
	if s.PktTokens < 1.0 {
		return false
	}
	s.PktTokens -= 1.0
	return true
}

// ValidatePeerAndAllow enforces exact peer address binding, applies per-session
// token-bucket rate limiting, and updates LastSeen atomically.
// Unauthenticated packets can never migrate s.Addr.
func (s *Session) ValidatePeerAndAllow(peerAddr netip.AddrPort, now time.Time) bool {
	s.mu.Lock()
	defer s.mu.Unlock()
	if s.Addr != peerAddr {
		return false
	}
	if !s.allowPacketLocked(now) {
		return false
	}
	s.LastSeen = now
	return true
}

// CanMigrateNAT checks and records an authenticated peer address change,
// capped at MaxNatMigrationsMin per minute.
func (s *Session) CanMigrateNAT(newAddr netip.AddrPort, now time.Time) bool {
	s.mu.Lock()
	defer s.mu.Unlock()
	if now.Sub(s.NatWindowAt) >= time.Minute {
		s.NatWindowAt = now
		s.NatMigrations = 0
	}
	if s.NatMigrations >= MaxNatMigrationsMin {
		return false
	}
	s.NatMigrations++
	s.Addr = newAddr
	s.LastSeen = now
	return true
}

func (s *Session) Touch(now time.Time) {
	s.mu.Lock()
	defer s.mu.Unlock()
	s.LastSeen = now
}

func (s *Session) LastSeenTime() time.Time {
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.LastSeen
}

func (s *Session) AddrCopy() netip.AddrPort {
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.Addr
}

// NextSeq allocates the next non-zero wrap-safe 16-bit sequence number (1..65535).
func (s *Session) NextSeq() uint16 {
	s.mu.Lock()
	defer s.mu.Unlock()
	s.LocalSeq++
	if s.LocalSeq == 0 {
		s.LocalSeq = 1
	}
	return s.LocalSeq
}

// ProcessAckAndSeq records an incoming sequence (if non-zero) and processes
// piggybacked ACKs atomically. Returns isDup=true for duplicate sequences.
func (s *Session) ProcessAckAndSeq(seq, ack uint16, ackBits uint32) (isDup bool) {
	isDup, _ = s.ProcessAckAndSeqCount(seq, ack, ackBits)
	return isDup
}

// ProcessAckAndSeqCount records an incoming sequence and returns both duplicate
// status and the number of newly acknowledged reliable outbound entries.
func (s *Session) ProcessAckAndSeqCount(seq, ack uint16, ackBits uint32) (isDup bool, ackedCount int) {
	s.mu.Lock()
	defer s.mu.Unlock()
	if seq != 0 {
		isDup = s.AckWin.Record(seq)
	}
	if !isDup {
		ackedCount = s.Reliable.AckCount(ack, ackBits)
	}
	return isDup, ackedCount
}

// AckState returns the latest remote seq and 32-bit ack mask for outgoing headers.
func (s *Session) AckState() (ack uint16, ackBits uint32) {
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.AckWin.RemoteSeq, s.AckWin.AckBits
}

func (s *Session) EnqueueReliable(seq uint16, pkt []byte, now time.Time) error {
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.Reliable.Enqueue(seq, pkt, now)
}

func (s *Session) DueRetransmits(now time.Time) ([][]byte, bool) {
	s.mu.Lock()
	defer s.mu.Unlock()
	rtt := s.Clock.SmoothedRTTMs
	if rtt <= 0 {
		rtt = 50.0
	}
	return s.Reliable.DueRetransmits(now, rtt)
}

func (s *Session) RecordClockSample(clientSentNs, serverRecvNs, rttNs int64) bool {
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.Clock.TryRecordSample(clientSentNs, serverRecvNs, rttNs)
}

func (s *Session) ToServerTimeMsOrFallback(clientTimestampNs uint64, fallbackServerMs int64) int64 {
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.Clock.ToServerTimeMsOrFallback(clientTimestampNs, fallbackServerMs)
}
