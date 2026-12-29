package main

import (
	"context"
	"crypto/ed25519"
	"crypto/rand"
	"crypto/x509"
	"encoding/pem"
	"net"
	"net/netip"
	"testing"
	"time"

	"github.com/golang-jwt/jwt/v5"
	"github.com/lightwars/lightwars/match-server/internal/admin"
	"github.com/lightwars/lightwars/match-server/internal/config"
	"github.com/lightwars/lightwars/match-server/internal/proto"
	"github.com/lightwars/lightwars/match-server/internal/room"
	"github.com/lightwars/lightwars/match-server/internal/sim"
	"github.com/lightwars/lightwars/match-server/internal/ticket"
)

func makeTestTicket(t *testing.T, priv ed25519.PrivateKey, userID, matchID, team string) string {
	t.Helper()
	now := time.Now()
	claims := ticket.Claims{
		Mid:     matchID,
		Room:    "TEST01",
		Team:    team,
		Name:    userID,
		Mode:    "ffa",
		Cap:     4,
		Players: 2,
		Lo:      []string{"pistol", "smg"},
		RegisteredClaims: jwt.RegisteredClaims{
			Issuer:    "lightwars-api",
			Audience:  jwt.ClaimStrings{"lightwars-match"},
			Subject:   userID,
			IssuedAt:  jwt.NewNumericDate(now.Add(-time.Second)),
			ExpiresAt: jwt.NewNumericDate(now.Add(5 * time.Minute)),
		},
	}
	tok := jwt.NewWithClaims(jwt.SigningMethodEdDSA, claims)
	tok.Header["kid"] = "ticket-k1"
	signed, err := tok.SignedString(priv)
	if err != nil {
		t.Fatalf("sign ticket: %v", err)
	}
	return signed
}

func startTestServer(t *testing.T) (*matchServer, netip.AddrPort, ed25519.PrivateKey, context.CancelFunc) {
	t.Helper()
	pub, priv, err := ed25519.GenerateKey(rand.Reader)
	if err != nil {
		t.Fatalf("keygen: %v", err)
	}
	der, err := x509.MarshalPKIXPublicKey(pub)
	if err != nil {
		t.Fatalf("marshal pubkey: %v", err)
	}
	pubPEM := string(pem.EncodeToMemory(&pem.Block{Type: "PUBLIC KEY", Bytes: der}))
	verifier, err := ticket.NewVerifier("", pubPEM)
	if err != nil {
		t.Fatalf("verifier: %v", err)
	}

	conn, err := net.ListenUDP("udp", &net.UDPAddr{IP: net.ParseIP("127.0.0.1"), Port: 0})
	if err != nil {
		t.Fatalf("listen udp: %v", err)
	}
	cfg, _ := config.Load()
	cfg.TickHz = 20
	metrics := &admin.Metrics{}
	srv := newMatchServer(cfg, conn, verifier, nil, metrics)

	ctx, cancel := context.WithCancel(context.Background())
	done := make(chan struct{})
	go func() {
		srv.serve(ctx)
		close(done)
	}()
	t.Cleanup(func() {
		cancel()
		_ = conn.Close()
		select {
		case <-done:
		case <-time.After(3 * time.Second):
			t.Error("server did not shut down cleanly")
		}
	})
	return srv, conn.LocalAddr().(*net.UDPAddr).AddrPort(), priv, cancel
}

func dialAndJoin(t *testing.T, srvAddr netip.AddrPort, tok string) (*net.UDPConn, uint64, uint8, uint16) {
	t.Helper()
	c, err := net.DialUDP("udp", nil, net.UDPAddrFromAddrPort(srvAddr))
	if err != nil {
		t.Fatalf("dial udp: %v", err)
	}
	t.Cleanup(func() { _ = c.Close() })
	_ = c.SetReadDeadline(time.Now().Add(2 * time.Second))

	// Hello (512 B padded)
	hello := make([]byte, 512)
	proto.EncodeHeader(hello, proto.Header{Type: proto.MsgHello, Seq: 1, PayloadLen: 512 - proto.HeaderSize})
	if _, err := c.Write(hello); err != nil {
		t.Fatalf("write hello: %v", err)
	}

	buf := make([]byte, proto.MaxDatagram)
	n, err := c.Read(buf)
	if err != nil {
		t.Fatalf("read challenge: %v", err)
	}
	h, err := proto.DecodeHeader(buf[:n])
	if err != nil || h.Type != proto.MsgChallenge {
		t.Fatalf("expected Challenge, got %+v err=%v", h, err)
	}
	var cookie [32]byte
	copy(cookie[:], buf[proto.HeaderSize:n])

	// Join (2-byte LE ticketLen)
	join, err := proto.AppendJoin(buf[:0], proto.Header{Seq: 2}, proto.Join{Cookie: cookie, Ticket: tok})
	if err != nil {
		t.Fatalf("AppendJoin: %v", err)
	}
	if _, err := c.Write(join); err != nil {
		t.Fatalf("write join: %v", err)
	}

	n, err = c.Read(buf)
	if err != nil {
		t.Fatalf("read welcome: %v", err)
	}
	wh, err := proto.DecodeHeader(buf[:n])
	if err != nil || wh.Type != proto.MsgWelcome {
		t.Fatalf("expected Welcome, got %+v err=%v", wh, err)
	}
	if wh.Seq == 0 {
		t.Fatal("Welcome must have non-zero server Seq")
	}
	if wh.Ack != 2 {
		t.Fatalf("Welcome should ack Join seq=2, got %d", wh.Ack)
	}
	return c, wh.SessionID, buf[proto.HeaderSize+8], wh.Seq
}

func TestLoopback_EndToEndEventsRelayAndHandlers(t *testing.T) {
	srv, srvAddr, priv, _ := startTestServer(t)

	// Pre-create room in PhasePlaying so ShotClaim executes immediately.
	st := sim.NewRoomStateAt("match-1", "ffa", 2, srv.cfg, 42, time.Now().UnixMilli())
	st.Phase = sim.PhasePlaying
	rn := room.NewRunner(st)
	rn.SetEventSink(srv.handleRoomEvents)
	srv.roomsMu.Lock()
	srv.rooms["match-1"] = rn
	srv.roomsMu.Unlock()
	rctx, rcancel := context.WithCancel(context.Background())
	defer rcancel()
	go rn.Run(rctx, nil)

	c1, sid1, slot1, welSeq1 := dialAndJoin(t, srvAddr, makeTestTicket(t, priv, "u1", "match-1", "none"))
	c2, sid2, slot2, welSeq2 := dialAndJoin(t, srvAddr, makeTestTicket(t, priv, "u2", "match-1", "none"))
	if slot1 == slot2 {
		t.Fatalf("expected distinct slots, both got %d", slot1)
	}

	// Send PlayerState from c1 (also acking Welcome) -> c2 must receive relay with Flags = slot1 << 1.
	psPkt := proto.AppendPlayerState(make([]byte, 0, 64), proto.Header{
		SessionID: sid1, Seq: 3, Ack: welSeq1,
	}, proto.PlayerState{PosX: 100, PosY: 0, PosZ: 200})
	if _, err := c1.Write(psPkt); err != nil {
		t.Fatalf("write PlayerState: %v", err)
	}

	// Ack Welcome from c2 via Equip.
	eqPkt := proto.AppendEquip(make([]byte, 0, 64), proto.Header{
		SessionID: sid2, Seq: 3, Ack: welSeq2,
	}, proto.Equip{WeaponIdx: 0})
	_, _ = c2.Write(eqPkt)

	// Send ShotClaim from c1 targeting slot2, then duplicate with same Seq=4 (must be suppressed).
	scPkt := proto.AppendShotClaim(make([]byte, 0, 64), proto.Header{
		Flags: proto.FlagReliable, SessionID: sid1, Seq: 4, Ack: welSeq1,
	}, proto.ShotClaim{
		ShotSeq: 1, WeaponIdx: 0, TargetID: slot2, HitZone: 1, ConfidencePct: 90, DistanceCm: 500,
	})
	_, _ = c1.Write(scPkt)
	_, _ = c1.Write(scPkt) // duplicate reliable request

	// Spoofed packet for sid1 from c2's socket must be rejected.
	spoof := proto.AppendEquip(make([]byte, 0, 64), proto.Header{SessionID: sid1, Seq: 99}, proto.Equip{WeaponIdx: 1})
	_, _ = c2.Write(spoof)

	var (
		shotAckCount  int
		damageCountC1 int
		damageCountC2 int
		seenC1        = make(map[uint16]bool)
		seenC2        = make(map[uint16]bool)
		gotRelayOnC2  bool
		gotMatchState bool
	)
	readUntil := func(conn *net.UDPConn, cb func(proto.Header, []byte)) {
		buf := make([]byte, proto.MaxDatagram)
		deadline := time.Now().Add(500 * time.Millisecond)
		for time.Now().Before(deadline) {
			_ = conn.SetReadDeadline(deadline)
			n, err := conn.Read(buf)
			if err != nil {
				return
			}
			h, err := proto.DecodeHeader(buf[:n])
			if err != nil {
				continue
			}
			if h.Seq == 0 {
				t.Errorf("server sent Seq=0 for msg type %d", h.Type)
			}
			cb(h, buf[proto.HeaderSize:n])
		}
	}

	readUntil(c1, func(h proto.Header, _ []byte) {
		if seenC1[h.Seq] {
			return // ignore reliable retransmits when counting distinct simulation events
		}
		seenC1[h.Seq] = true
		switch h.Type {
		case proto.MsgShotAck:
			shotAckCount++
		case proto.MsgDamageEvent:
			damageCountC1++
		case proto.MsgMatchState:
			gotMatchState = true
		}
	})
	readUntil(c2, func(h proto.Header, _ []byte) {
		if seenC2[h.Seq] {
			return
		}
		seenC2[h.Seq] = true
		switch h.Type {
		case proto.MsgDamageEvent:
			damageCountC2++
		case proto.MsgPlayerState:
			if h.Flags>>1 == slot1 {
				gotRelayOnC2 = true
			}
		}
	})

	if shotAckCount != 1 {
		t.Fatalf("expected exactly 1 distinct ShotAck (dup suppressed), got %d", shotAckCount)
	}
	if damageCountC1 != 1 || damageCountC2 != 1 {
		t.Fatalf("expected exactly 1 distinct DamageEvent broadcast per client: c1=%d c2=%d", damageCountC1, damageCountC2)
	}
	if !gotRelayOnC2 {
		t.Fatalf("c2 did not receive PlayerState relay with sender slot=%d in Flags>>1", slot1)
	}
	if !gotMatchState {
		t.Fatal("c1 did not receive MatchState snapshot")
	}
	if srv.metrics.ReliableAcked.Load() == 0 {
		t.Fatal("expected ReliableAcked metric > 0")
	}
	if srv.metrics.InvalidRequests.Load() == 0 {
		t.Fatal("expected spoofed packet to increment InvalidRequests")
	}

	// Graceful Leave removes session without removing roster entry.
	leave := make([]byte, proto.HeaderSize)
	proto.EncodeHeader(leave, proto.Header{Type: proto.MsgLeave, Flags: proto.FlagReliable, SessionID: sid1, Seq: 5, Ack: welSeq1})
	_, _ = c1.Write(leave)
	time.Sleep(100 * time.Millisecond)
	if _, ok := srv.sessions.Get(sid1); ok {
		t.Fatal("expected session sid1 deleted after MsgLeave")
	}
}

func TestServer_OutboundQueueSaturation(t *testing.T) {
	cfg, _ := config.Load()
	metrics := &admin.Metrics{}
	srv := newMatchServer(cfg, nil, nil, nil, metrics)
	addr := netip.MustParseAddrPort("127.0.0.1:7777")
	pkt := make([]byte, 32)
	for i := 0; i < outboundQueueCap; i++ {
		if !srv.enqueueOutbound(addr, pkt) {
			t.Fatalf("expected enqueue %d to succeed", i)
		}
	}
	if srv.enqueueOutbound(addr, pkt) {
		t.Fatal("expected enqueue beyond outboundQueueCap to fail without blocking")
	}
	if srv.metrics.OutboundQueueFull.Load() != 1 || srv.metrics.DroppedOutEvents.Load() != 1 {
		t.Fatalf("unexpected saturation metrics: full=%d dropped=%d",
			srv.metrics.OutboundQueueFull.Load(), srv.metrics.DroppedOutEvents.Load())
	}
}
