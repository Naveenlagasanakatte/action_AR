package transport

import (
	"crypto/hmac"
	"crypto/sha256"
	"encoding/binary"
	"errors"
	"net/netip"
	"sync"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/proto"
)

const (
	MaxReliableQueue = 64
	MaxRetransmits   = 8
	CookieTTLSeconds = 10
	MaxCookieBuckets = 4096
)

var ErrReliableOverflow = errors.New("reliable queue overflow")

type ReliableEntry struct {
	Seq     uint16
	Packet  []byte
	SentAt  time.Time
	Retries int
}

// ReliableQueue manages Gaffer-style per-session reliable delivery (cap 64, max 8 retries).
type ReliableQueue struct {
	entries []ReliableEntry
}

func (q *ReliableQueue) Enqueue(seq uint16, pkt []byte, now time.Time) error {
	if len(q.entries) >= MaxReliableQueue {
		return ErrReliableOverflow
	}
	cp := make([]byte, len(pkt))
	copy(cp, pkt)
	q.entries = append(q.entries, ReliableEntry{Seq: seq, Packet: cp, SentAt: now})
	return nil
}

func (q *ReliableQueue) Ack(ack uint16, ackBits uint32) {
	_ = q.AckCount(ack, ackBits)
}

// AckCount removes acknowledged entries and returns how many were newly cleared.
func (q *ReliableQueue) AckCount(ack uint16, ackBits uint32) int {
	acked := 0
	kept := q.entries[:0]
	for _, e := range q.entries {
		if e.Seq == ack {
			acked++
			continue
		}
		diff := ack - e.Seq
		if diff >= 1 && diff <= 32 && (ackBits&(1<<(diff-1))) != 0 {
			acked++
			continue
		}
		kept = append(kept, e)
	}
	q.entries = kept
	return acked
}

func (q *ReliableQueue) DueRetransmits(now time.Time, smoothedRTTMs float64) ([][]byte, bool) {
	rto := time.Duration(max(100.0, 2.0*smoothedRTTMs)) * time.Millisecond
	var out [][]byte
	for i := range q.entries {
		e := &q.entries[i]
		if now.Sub(e.SentAt) >= rto {
			if e.Retries >= MaxRetransmits {
				return nil, false
			}
			e.Retries++
			e.SentAt = now
			out = append(out, e.Packet)
		}
	}
	return out, true
}

// AckWindow tracks the latest remote sequence + 32-bit ackBits window.
type AckWindow struct {
	Initialized bool
	RemoteSeq   uint16
	AckBits     uint32
}

func (w *AckWindow) Record(seq uint16) (isDup bool) {
	if !w.Initialized {
		w.Initialized = true
		w.RemoteSeq = seq
		w.AckBits = 0
		return false
	}
	if seq == w.RemoteSeq {
		return true
	}
	if proto.SeqGreater(seq, w.RemoteSeq) {
		shift := seq - w.RemoteSeq
		if shift >= 32 {
			w.AckBits = 0
		} else {
			w.AckBits = (w.AckBits << shift) | (1 << (shift - 1))
		}
		w.RemoteSeq = seq
		return false
	}
	diff := w.RemoteSeq - seq
	if diff >= 1 && diff <= 32 {
		mask := uint32(1) << (diff - 1)
		if (w.AckBits & mask) != 0 {
			return true
		}
		w.AckBits |= mask
		return false
	}
	return true
}

// CookieIssuer provides stateless HMAC-SHA256 cookies for Hello -> Challenge -> Join.
type CookieIssuer struct {
	secret [32]byte
}

func NewCookieIssuer(secret [32]byte) *CookieIssuer {
	return &CookieIssuer{secret: secret}
}

func (c *CookieIssuer) Issue(addr netip.AddrPort, now time.Time) [32]byte {
	var out [32]byte
	ts := uint64(now.Unix())
	binary.LittleEndian.PutUint64(out[0:8], ts)
	mac := c.computeTag(addr, ts)
	copy(out[8:32], mac[:24])
	return out
}

func (c *CookieIssuer) Verify(addr netip.AddrPort, cookie [32]byte, now time.Time) bool {
	ts := binary.LittleEndian.Uint64(cookie[0:8])
	if now.Unix() < int64(ts) || now.Unix()-int64(ts) > CookieTTLSeconds {
		return false
	}
	expected := c.computeTag(addr, ts)
	return hmac.Equal(cookie[8:32], expected[:24])
}

func (c *CookieIssuer) computeTag(addr netip.AddrPort, ts uint64) [32]byte {
	m := hmac.New(sha256.New, c.secret[:])
	var tsBuf [8]byte
	binary.LittleEndian.PutUint64(tsBuf[:], ts)
	m.Write(tsBuf[:])
	_, _ = m.Write([]byte(addr.String()))
	var sum [32]byte
	copy(sum[:], m.Sum(nil))
	return sum
}

// BoundedTokenBuckets prevents spoofed-source floods from exhausting memory.
type BoundedTokenBuckets struct {
	mu      sync.Mutex
	buckets map[netip.Addr]*tb
}

type tb struct {
	tokens float64
	last   time.Time
}

func NewBoundedTokenBuckets() *BoundedTokenBuckets {
	return &BoundedTokenBuckets{buckets: make(map[netip.Addr]*tb, 256)}
}

func (b *BoundedTokenBuckets) Allow(ip netip.Addr, ratePerSec, burst float64, now time.Time) bool {
	b.mu.Lock()
	defer b.mu.Unlock()
	if len(b.buckets) >= MaxCookieBuckets {
		// Evict one entry to keep memory strictly bounded
		for k := range b.buckets {
			delete(b.buckets, k)
			break
		}
	}
	entry, ok := b.buckets[ip]
	if !ok {
		b.buckets[ip] = &tb{tokens: burst - 1, last: now}
		return true
	}
	elapsed := now.Sub(entry.last).Seconds()
	entry.last = now
	entry.tokens = min(burst, entry.tokens+elapsed*ratePerSec)
	if entry.tokens < 1.0 {
		return false
	}
	entry.tokens -= 1.0
	return true
}
