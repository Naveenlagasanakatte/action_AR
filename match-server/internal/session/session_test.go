package session

import (
	"fmt"
	"net/netip"
	"sync"
	"testing"
	"time"
)

func TestSession_SpoofedPeerAddressRejected(t *testing.T) {
	mgr := NewManager(10)
	t0 := time.Unix(1_700_000_000, 0)
	legit := netip.MustParseAddrPort("203.0.113.10:40000")
	spoof := netip.MustParseAddrPort("198.51.100.99:55555")

	s, ok := mgr.Create("u1", "m1", 1, legit, t0)
	if !ok {
		t.Fatal("Create failed")
	}

	// Spoofed packet must be rejected without mutating Addr or LastSeen.
	if s.ValidatePeerAndAllow(spoof, t0.Add(2*time.Second)) {
		t.Fatal("expected spoofed peer address to be rejected")
	}
	if s.AddrCopy() != legit {
		t.Fatalf("peer address mutated by spoofed packet: got %v, want %v", s.AddrCopy(), legit)
	}
	if !s.LastSeenTime().Equal(t0) {
		t.Fatalf("LastSeen mutated by spoofed packet: got %v, want %v", s.LastSeenTime(), t0)
	}

	// Legitimate packet succeeds and advances LastSeen.
	t1 := t0.Add(100 * time.Millisecond)
	if !s.ValidatePeerAndAllow(legit, t1) {
		t.Fatal("expected legitimate peer packet to be allowed")
	}
	if !s.LastSeenTime().Equal(t1) {
		t.Fatalf("LastSeen not updated: got %v, want %v", s.LastSeenTime(), t1)
	}
}

func TestSession_UnknownDeleteAndReapIdle(t *testing.T) {
	mgr := NewManager(10)
	t0 := time.Unix(1_700_000_000, 0)
	a1 := netip.MustParseAddrPort("127.0.0.1:1001")
	a2 := netip.MustParseAddrPort("127.0.0.1:1002")

	if _, ok := mgr.Get(99999); ok {
		t.Fatal("expected unknown session lookup to fail")
	}

	s1, _, ok := mgr.CreateReplacing("u1", "m1", 1, a1, t0)
	if !ok {
		t.Fatal("CreateReplacing u1 failed")
	}
	s2, _, ok := mgr.CreateReplacing("u2", "m1", 2, a2, t0.Add(4*time.Second))
	if !ok {
		t.Fatal("CreateReplacing u2 failed")
	}

	// Reaping at t0+6s should expire u1 (idle 6s) and keep u2 (idle 2s).
	expired := mgr.ReapIdle(t0.Add(6*time.Second), IdleTimeoutSec*time.Second)
	if len(expired) != 1 || expired[0].ID != s1.ID {
		t.Fatalf("expected only s1 expired, got %+v", expired)
	}
	if _, ok := mgr.Get(s1.ID); ok {
		t.Fatal("expired session s1 still present")
	}
	if _, ok := mgr.Get(s2.ID); !ok {
		t.Fatal("active session s2 was unexpectedly reaped")
	}

	// Reconnect u2 on a new session; deleting old s2 ID must not delete the new mapping.
	s2New, replaced, ok := mgr.CreateReplacing("u2", "m1", 2, a2, t0.Add(7*time.Second))
	if !ok || !replaced {
		t.Fatalf("expected reconnect replacement: ok=%v replaced=%v", ok, replaced)
	}
	if _, deleted := mgr.Delete(s2.ID); deleted {
		t.Fatal("stale session ID should already have been removed")
	}
	if cur, ok := mgr.GetByUser("u2"); !ok || cur.ID != s2New.ID {
		t.Fatal("new session mapping for u2 was lost")
	}
}

func TestSession_AuthenticatedReconnectPreservesNATLimit(t *testing.T) {
	mgr := NewManager(10)
	t0 := time.Unix(1_700_000_000, 0)
	addr := func(port int) netip.AddrPort {
		return netip.MustParseAddrPort(fmt.Sprintf("203.0.113.1:%d", port))
	}

	s, ok := mgr.Create("u1", "m1", 1, addr(1000), t0)
	if !ok {
		t.Fatal("Create failed")
	}

	// Up to MaxNatMigrationsMin (3) migrations allowed within 1 minute.
	for i := 1; i <= MaxNatMigrationsMin; i++ {
		nextAddr := addr(1000 + i)
		if !s.CanMigrateNAT(nextAddr, t0.Add(time.Duration(i)*time.Second)) {
			t.Fatalf("migration %d should have succeeded", i)
		}
		var replaced bool
		s, replaced, ok = mgr.CreateReplacing("u1", "m1", 1, nextAddr, t0.Add(time.Duration(i)*time.Second))
		if !ok || !replaced {
			t.Fatalf("CreateReplacing %d failed: ok=%v replaced=%v", i, ok, replaced)
		}
	}

	// 4th migration within the same minute must be rejected even after CreateReplacing.
	if s.CanMigrateNAT(addr(2000), t0.Add(10*time.Second)) {
		t.Fatal("expected 4th NAT migration within 1 minute to be rejected")
	}

	// Window resets after 1 minute.
	if !s.CanMigrateNAT(addr(2001), t0.Add(61*time.Second)) {
		t.Fatal("expected NAT migration after 1 minute window reset to succeed")
	}
}

func TestSession_ConcurrentAccessAndReliableSeq(t *testing.T) {
	mgr := NewManager(64)
	t0 := time.Unix(1_700_000_000, 0)
	addr := netip.MustParseAddrPort("192.0.2.10:7777")
	s, ok := mgr.Create("u1", "m1", 1, addr, t0)
	if !ok {
		t.Fatal("Create failed")
	}

	// Verify NextSeq skips 0 on wrap.
	s.mu.Lock()
	s.LocalSeq = 65535
	s.mu.Unlock()
	if got := s.NextSeq(); got != 1 {
		t.Fatalf("expected NextSeq wrap to 1 (skipping 0), got %d", got)
	}

	var wg sync.WaitGroup
	for g := 0; g < 8; g++ {
		wg.Add(1)
		go func(id int) {
			defer wg.Done()
			for i := 0; i < 200; i++ {
				now := t0.Add(time.Duration(i) * time.Millisecond)
				_ = s.ValidatePeerAndAllow(addr, now)
				_ = s.ValidatePeerAndAllow(netip.MustParseAddrPort("198.51.100.1:9999"), now)
				seq := s.NextSeq()
				if seq == 0 {
					t.Error("NextSeq returned 0")
				}
				_ = s.EnqueueReliable(seq, []byte{1, 2, 3}, now)
				_ = s.ProcessAckAndSeq(seq, seq, 0x1)
				_, _ = s.AckState()
				_, _ = s.DueRetransmits(now.Add(200 * time.Millisecond))
				_ = s.LastSeenTime()
				_ = s.AddrCopy()
				s.RecordClockSample(int64(i*1000), int64(i*1000+5000), 10_000)
				if id == 0 && i%50 == 0 {
					_, _, _ = mgr.CreateReplacing("u-temp", "m1", 2, addr, now)
					_ = mgr.ReapIdle(now.Add(10*time.Second), IdleTimeoutSec*time.Second)
				}
			}
		}(g)
	}
	wg.Wait()
}
