package main

import (
	"context"
	"crypto/rand"
	"errors"
	"log/slog"
	"net"
	"net/http"
	"net/netip"
	"os"
	"os/signal"
	"sync"
	"syscall"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/admin"
	"github.com/lightwars/lightwars/match-server/internal/config"
	"github.com/lightwars/lightwars/match-server/internal/proto"
	"github.com/lightwars/lightwars/match-server/internal/results"
	"github.com/lightwars/lightwars/match-server/internal/room"
	"github.com/lightwars/lightwars/match-server/internal/session"
	"github.com/lightwars/lightwars/match-server/internal/sim"
	"github.com/lightwars/lightwars/match-server/internal/ticket"
	"github.com/lightwars/lightwars/match-server/internal/transport"
	"github.com/lightwars/lightwars/match-server/internal/weapons"
)

const (
	outboundQueueCap    = 1024
	retransmitInterval  = 50 * time.Millisecond
	maxConcurrentResult = 16
)

type outboundPacket struct {
	addr netip.AddrPort
	data []byte
}

type matchServer struct {
	cfg           config.Config
	conn          *net.UDPConn
	verifier      *ticket.Verifier
	cookies       *transport.CookieIssuer
	unauthBuckets *transport.BoundedTokenBuckets
	sessions      *session.Manager
	metrics       *admin.Metrics
	poster        *results.Poster
	startMs       int64

	roomsMu   sync.Mutex
	rooms     map[string]*room.Runner
	outbound  chan outboundPacket
	wg        sync.WaitGroup
	resultSem chan struct{}
	resultWG  sync.WaitGroup
}

func newMatchServer(cfg config.Config, conn *net.UDPConn, verifier *ticket.Verifier, poster *results.Poster, metrics *admin.Metrics) *matchServer {
	var cookieSecret [32]byte
	_, _ = rand.Read(cookieSecret[:])
	return &matchServer{
		cfg:           cfg,
		conn:          conn,
		verifier:      verifier,
		cookies:       transport.NewCookieIssuer(cookieSecret),
		unauthBuckets: transport.NewBoundedTokenBuckets(),
		sessions:      session.NewManager(cfg.MaxSessions),
		metrics:       metrics,
		poster:        poster,
		startMs:       time.Now().UnixMilli(),
		rooms:         make(map[string]*room.Runner),
		outbound:      make(chan outboundPacket, outboundQueueCap),
		resultSem:     make(chan struct{}, maxConcurrentResult),
	}
}

func (s *matchServer) enqueueOutbound(addr netip.AddrPort, pkt []byte) bool {
	cp := make([]byte, len(pkt))
	copy(cp, pkt)
	select {
	case s.outbound <- outboundPacket{addr: addr, data: cp}:
		return true
	default:
		s.metrics.OutboundQueueFull.Add(1)
		s.metrics.DroppedOutEvents.Add(1)
		return false
	}
}

func (s *matchServer) sendToSession(sess *session.Session, reliable bool, flags uint8, now time.Time, encode func(dst []byte, h proto.Header) []byte) bool {
	seq := sess.NextSeq()
	ack, ackBits := sess.AckState()
	if reliable {
		flags |= proto.FlagReliable
	}
	h := proto.Header{
		SessionID: sess.ID,
		Flags:     flags,
		Seq:       seq,
		Ack:       ack,
		AckBits:   ackBits,
	}
	var stackBuf [proto.MaxDatagram]byte
	pkt := encode(stackBuf[:0], h)
	if reliable {
		if err := sess.EnqueueReliable(seq, pkt, now); err != nil {
			s.metrics.DroppedOutEvents.Add(1)
			slog.Warn("reliable queue overflow", "session_id", sess.ID, "err", err)
			return false
		}
	}
	return s.enqueueOutbound(sess.AddrCopy(), pkt)
}

func (s *matchServer) handleRoomEvents(matchID string, events []sim.OutEvent, matchState *proto.MatchState) {
	if len(events) == 0 && matchState == nil {
		return
	}
	targets := s.sessions.SnapshotMatch(matchID)
	if len(targets) == 0 {
		return
	}
	now := time.Now()

	for i := range events {
		ev := events[i]
		switch ev.Kind {
		case proto.MsgShotAck:
			for _, t := range targets {
				if t.PlayerSlot == ev.TargetSlot {
					s.sendToSession(t, true, 0, now, func(dst []byte, h proto.Header) []byte {
						return proto.AppendShotAck(dst, h, ev.ShotAck)
					})
					break
				}
			}
		case proto.MsgDamageEvent:
			for _, t := range targets {
				s.sendToSession(t, true, 0, now, func(dst []byte, h proto.Header) []byte {
					return proto.AppendDamageEvent(dst, h, ev.DamageEvent)
				})
			}
		case proto.MsgRespawn:
			for _, t := range targets {
				s.sendToSession(t, true, 0, now, func(dst []byte, h proto.Header) []byte {
					return proto.AppendRespawn(dst, h, ev.Respawn)
				})
			}
		case proto.MsgTacticalEvent:
			if ev.TacticalEvent.Result == 0 {
				for _, t := range targets {
					s.sendToSession(t, true, 0, now, func(dst []byte, h proto.Header) []byte {
						return proto.AppendTacticalEvent(dst, h, ev.TacticalEvent)
					})
				}
			} else {
				for _, t := range targets {
					if t.PlayerSlot == ev.TargetSlot {
						s.sendToSession(t, true, 0, now, func(dst []byte, h proto.Header) []byte {
							return proto.AppendTacticalEvent(dst, h, ev.TacticalEvent)
						})
						break
					}
				}
			}
		}
	}

	if matchState != nil {
		ms := *matchState
		for _, t := range targets {
			s.sendToSession(t, false, 0, now, func(dst []byte, h proto.Header) []byte {
				return proto.AppendMatchState(dst, h, ms)
			})
		}
	}
}

func (s *matchServer) runWriter(ctx context.Context) {
	defer s.wg.Done()
	for {
		select {
		case <-ctx.Done():
			// Best-effort drain already-queued packets while conn may still be open.
			for {
				select {
				case pkt := <-s.outbound:
					if _, err := s.conn.WriteToUDPAddrPort(pkt.data, pkt.addr); err == nil {
						s.metrics.PacketsOut.Add(1)
					}
				default:
					return
				}
			}
		case pkt := <-s.outbound:
			if _, err := s.conn.WriteToUDPAddrPort(pkt.data, pkt.addr); err == nil {
				s.metrics.PacketsOut.Add(1)
			}
		}
	}
}

func (s *matchServer) runReaper(ctx context.Context) {
	defer s.wg.Done()
	ticker := time.NewTicker(time.Second)
	defer ticker.Stop()
	idleTimeout := time.Duration(session.IdleTimeoutSec) * time.Second
	for {
		select {
		case <-ctx.Done():
			return
		case now := <-ticker.C:
			expired := s.sessions.ReapIdle(now, idleTimeout)
			if len(expired) == 0 {
				continue
			}
			nowMs := now.UnixMilli()
			cutoffMs := now.Add(-idleTimeout).UnixMilli()
			for _, sess := range expired {
				s.metrics.ActiveSess.Add(-1)
				s.roomsMu.Lock()
				runner := s.rooms[sess.MatchID]
				s.roomsMu.Unlock()
				if runner != nil {
					runner.MarkPlayerDisconnected(sess.UserID, nowMs, cutoffMs)
				}
			}
		}
	}
}

func (s *matchServer) runRetransmits(ctx context.Context) {
	defer s.wg.Done()
	ticker := time.NewTicker(retransmitInterval)
	defer ticker.Stop()
	for {
		select {
		case <-ctx.Done():
			return
		case now := <-ticker.C:
			snaps := s.sessions.Snapshot()
			for _, sess := range snaps {
				pkts, ok := sess.DueRetransmits(now)
				if !ok {
					s.metrics.ReliableExpired.Add(1)
					if _, deleted := s.sessions.Delete(sess.ID); deleted {
						s.metrics.ActiveSess.Add(-1)
					}
					s.roomsMu.Lock()
					runner := s.rooms[sess.MatchID]
					s.roomsMu.Unlock()
					if runner != nil {
						runner.MarkPlayerDisconnected(sess.UserID, now.UnixMilli(), 0)
					}
					continue
				}
				addr := sess.AddrCopy()
				for _, pkt := range pkts {
					if s.enqueueOutbound(addr, pkt) {
						s.metrics.ReliableRetransmits.Add(1)
					}
				}
			}
		}
	}
}

func (s *matchServer) onRoomEnded(mid string, runner *room.Runner, ended *sim.RoomState) {
	// Durably persist the match result BEFORE removing room state.
	var (
		outboxPath string
		raw        []byte
		persistOK  bool
	)
	if ended.PlayStartMs > 0 && s.poster != nil {
		res, err := results.BuildMatchResult(ended)
		if err != nil {
			s.metrics.ResultsFailed.Add(1)
			slog.Error("build match result failed", "match_id", mid, "err", err)
		} else {
			outboxPath, raw, err = s.poster.Persist(res)
			if err != nil {
				s.metrics.ResultsFailed.Add(1)
				slog.Error("persist match result failed", "match_id", mid, "err", err)
			} else {
				persistOK = true
			}
		}
	}

	// Free room map entry even when backend HTTP delivery is slow or unavailable.
	s.roomsMu.Lock()
	if s.rooms[mid] == runner {
		delete(s.rooms, mid)
	}
	s.roomsMu.Unlock()
	s.metrics.ActiveRooms.Add(-1)

	if !persistOK {
		return
	}
	select {
	case s.resultSem <- struct{}{}:
		s.resultWG.Add(1)
		go func() {
			defer func() {
				<-s.resultSem
				s.resultWG.Done()
			}()
			postCtx, cancel := context.WithTimeout(context.Background(), s.cfg.DrainTimeout)
			defer cancel()
			if err := s.poster.DeliverPersisted(postCtx, mid, raw, outboxPath); err != nil {
				var permErr *results.PermanentError
				if errors.As(err, &permErr) {
					s.metrics.ResultsRejected.Add(1)
					slog.Error("match result permanently rejected; preserved for recovery",
						"match_id", mid, "status", permErr.StatusCode, "rejected_path", permErr.RejectedPath)
					return
				}
				s.metrics.ResultsFailed.Add(1)
				slog.Warn("match result retained in outbox", "match_id", mid, "err", err)
				return
			}
			s.metrics.ResultsPosted.Add(1)
		}()
	default:
		slog.Warn("result delivery saturated; retained in outbox", "match_id", mid)
	}
}

func (s *matchServer) serve(ctx context.Context) {
	s.wg.Add(3)
	go s.runWriter(ctx)
	go s.runReaper(ctx)
	go s.runRetransmits(ctx)

	if s.poster != nil && s.poster.OutboxDir != "" {
		s.resultWG.Add(1)
		go func() {
			defer s.resultWG.Done()
			sent, failed, quarantined := s.poster.ReplayOutbox(ctx)
			if sent > 0 {
				s.metrics.ResultsPosted.Add(int64(sent))
			}
			if failed > 0 {
				s.metrics.ResultsFailed.Add(int64(failed))
			}
			if sent > 0 || failed > 0 || quarantined > 0 {
				slog.Info("outbox startup replay complete", "sent", sent, "failed", failed, "quarantined", quarantined)
			}
		}()
	}

	buf := make([]byte, proto.MaxDatagram)
	var outBuf [proto.MaxDatagram]byte

	for {
		n, peerAddr, err := s.conn.ReadFromUDPAddrPort(buf)
		if err != nil {
			if ctx.Err() != nil || errors.Is(err, net.ErrClosed) {
				break
			}
			continue
		}
		s.metrics.PacketsIn.Add(1)
		now := time.Now()
		s.handleDatagram(ctx, buf[:n], peerAddr, now, outBuf[:0])
	}

	s.wg.Wait()
	// Wait for in-flight result deliveries bounded by DrainTimeout so shutdown never hangs.
	done := make(chan struct{})
	go func() {
		s.resultWG.Wait()
		close(done)
	}()
	drainTimeout := s.cfg.DrainTimeout
	if drainTimeout <= 0 {
		drainTimeout = 5 * time.Second
	}
	timer := time.NewTimer(drainTimeout)
	select {
	case <-done:
		timer.Stop()
	case <-timer.C:
		slog.Warn("shutdown drain timeout reached with result posts pending in outbox")
	}
}

func (s *matchServer) handleDatagram(ctx context.Context, raw []byte, peerAddr netip.AddrPort, now time.Time, outBuf []byte) {
	h, err := proto.DecodeHeader(raw)
	if err != nil {
		s.metrics.InvalidRequests.Add(1)
		if errors.Is(err, proto.ErrBadVersion) {
			rej := proto.AppendReject(outBuf[:0], proto.Header{}, 1)
			if len(rej) <= len(raw) {
				s.enqueueOutbound(peerAddr, rej)
			}
		}
		return
	}

	payload := raw[proto.HeaderSize:]
	switch h.Type {
	case proto.MsgPing:
		p, err := proto.DecodePing(payload)
		if err != nil {
			s.metrics.InvalidRequests.Add(1)
			return
		}
		if h.SessionID != 0 {
			sess, ok := s.sessions.Get(h.SessionID)
			if !ok || !sess.ValidatePeerAndAllow(peerAddr, now) {
				s.metrics.InvalidRequests.Add(1)
				return
			}
			if isDup, acked := sess.ProcessAckAndSeqCount(h.Seq, h.Ack, h.AckBits); !isDup && acked > 0 {
				s.metrics.ReliableAcked.Add(int64(acked))
			}
			s.sendToSession(sess, false, 0, now, func(dst []byte, hdr proto.Header) []byte {
				return proto.AppendPong(dst, hdr, proto.Pong{
					ClientTimeNs: p.ClientTimeNs,
					ServerTimeMs: uint32(now.UnixMilli() - s.startMs),
				})
			})
			return
		}
		pong := proto.AppendPong(outBuf[:0], proto.Header{Seq: h.Seq}, proto.Pong{
			ClientTimeNs: p.ClientTimeNs,
			ServerTimeMs: uint32(now.UnixMilli() - s.startMs),
		})
		s.enqueueOutbound(peerAddr, pong)

	case proto.MsgHello:
		if len(raw) < 512 || !s.unauthBuckets.Allow(peerAddr.Addr(), 10, 20, now) {
			return
		}
		c := s.cookies.Issue(peerAddr, now)
		chal := proto.AppendChallenge(outBuf[:0], proto.Header{}, proto.Challenge{Cookie: c})
		s.enqueueOutbound(peerAddr, chal)

	case proto.MsgJoin:
		if !s.unauthBuckets.Allow(peerAddr.Addr(), 10, 20, now) {
			return
		}
		j, err := proto.DecodeJoin(payload)
		if err != nil {
			s.metrics.InvalidRequests.Add(1)
			return
		}
		if !s.cookies.Verify(peerAddr, j.Cookie, now) {
			s.metrics.InvalidRequests.Add(1)
			return
		}
		claims, err := s.verifier.Verify(j.Ticket, now)
		if err != nil {
			s.metrics.InvalidRequests.Add(1)
			rej := proto.AppendReject(outBuf[:0], proto.Header{}, 2)
			s.enqueueOutbound(peerAddr, rej)
			return
		}

		var lo [3]uint8
		loCount := 0
		for _, wid := range claims.Lo {
			if idx, ok := weapons.IndexOf(wid); ok && loCount < 3 {
				lo[loCount] = idx
				loCount++
			}
		}
		if loCount == 0 {
			lo[0] = 0
			loCount = 1
		}

		if oldSess, hasOld := s.sessions.GetByUser(claims.Subject); hasOld && oldSess.MatchID == claims.Mid && oldSess.AddrCopy() != peerAddr {
			if !oldSess.CanMigrateNAT(peerAddr, now) {
				rej := proto.AppendReject(outBuf[:0], proto.Header{}, 3)
				s.enqueueOutbound(peerAddr, rej)
				return
			}
		}

		var slot uint8
		var joinErr error
		for attempt := 0; attempt < 2; attempt++ {
			s.roomsMu.Lock()
			runner, exists := s.rooms[claims.Mid]
			if !exists || runner.IsClosing() {
				if !exists && len(s.rooms) >= s.cfg.MaxRooms {
					s.roomsMu.Unlock()
					joinErr = room.ErrRoomFull
					break
				}
				mid := claims.Mid
				st := sim.NewRoomStateAt(mid, claims.Mode, claims.Players, s.cfg, now.UnixNano(), now.UnixMilli())
				newRunner := room.NewRunner(st)
				newRunner.SetEventSink(s.handleRoomEvents)
				runner = newRunner
				s.rooms[mid] = newRunner
				s.metrics.ActiveRooms.Add(1)
				s.wg.Add(1)
				go func() {
					defer s.wg.Done()
					newRunner.Run(ctx, func(ended *sim.RoomState) {
						s.onRoomEnded(mid, newRunner, ended)
					})
				}()
			}
			s.roomsMu.Unlock()

			joinCtx, cancel := context.WithTimeout(ctx, 250*time.Millisecond)
			slot, joinErr = runner.AddOrReconnectPlayer(joinCtx, claims.Subject, claims.Team, lo[:loCount], now.UnixMilli())
			cancel()
			if !errors.Is(joinErr, room.ErrRoomClosed) {
				break
			}
		}
		if joinErr != nil {
			rej := proto.AppendReject(outBuf[:0], proto.Header{}, 4)
			s.enqueueOutbound(peerAddr, rej)
			return
		}

		sess, replaced, ok := s.sessions.CreateReplacing(claims.Subject, claims.Mid, slot, peerAddr, now)
		if !ok {
			return
		}
		var teamID uint8
		switch claims.Team {
		case "red":
			teamID = 1
		case "blue":
			teamID = 2
		}
		if !replaced {
			s.metrics.ActiveSess.Add(1)
		}
		sess.ProcessAckAndSeqCount(h.Seq, h.Ack, h.AckBits)
		s.sendToSession(sess, true, 0, now, func(dst []byte, hdr proto.Header) []byte {
			return proto.AppendWelcome(dst, hdr, proto.Welcome{
				SessionID:       sess.ID,
				PlayerSlot:      slot,
				Team:            teamID,
				WeaponTableHash: weapons.TableHash(),
			})
		})

	default:
		sess, ok := s.sessions.Get(h.SessionID)
		if !ok || !sess.ValidatePeerAndAllow(peerAddr, now) {
			s.metrics.InvalidRequests.Add(1)
			return
		}
		isDup, acked := sess.ProcessAckAndSeqCount(h.Seq, h.Ack, h.AckBits)
		if acked > 0 {
			s.metrics.ReliableAcked.Add(int64(acked))
		}
		if isDup && (h.Flags&proto.FlagReliable) != 0 {
			return
		}

		s.roomsMu.Lock()
		runner := s.rooms[sess.MatchID]
		s.roomsMu.Unlock()
		if runner == nil {
			return
		}
		slot := sess.PlayerSlot

		switch h.Type {
		case proto.MsgPlayerState:
			ps, err := proto.DecodePlayerState(payload)
			if err != nil {
				s.metrics.InvalidRequests.Add(1)
				return
			}
			if !runner.Enqueue(func(rs *sim.RoomState, nowMs int64) {
				rs.HandlePlayerState(slot, ps, nowMs)
			}) {
				s.metrics.DroppedInbox.Add(1)
			}
			// Relay pose hint to other sessions in the match with sender slot in Flags >> 1
			// (matching Unity NetworkConnectionManager.cs:433).
			relayFlags := slot << 1
			for _, t := range s.sessions.SnapshotMatch(sess.MatchID) {
				if t.ID != sess.ID {
					s.sendToSession(t, false, relayFlags, now, func(dst []byte, hdr proto.Header) []byte {
						return proto.AppendPlayerState(dst, hdr, ps)
					})
				}
			}

		case proto.MsgShotClaim:
			sc, err := proto.DecodeShotClaim(payload)
			if err != nil {
				s.metrics.InvalidRequests.Add(1)
				return
			}
			if !runner.EnqueueEvent(func(rs *sim.RoomState, nowMs int64, events []sim.OutEvent) []sim.OutEvent {
				claimMs := sess.ToServerTimeMsOrFallback(sc.ClientTimestamp, nowMs)
				events, _ = rs.HandleShotClaim(slot, sc, claimMs, nowMs, events)
				return events
			}) {
				s.metrics.DroppedInbox.Add(1)
			}

		case proto.MsgTacticalUse:
			tu, err := proto.DecodeTacticalUse(payload)
			if err != nil {
				s.metrics.InvalidRequests.Add(1)
				return
			}
			if !runner.EnqueueEvent(func(rs *sim.RoomState, nowMs int64, events []sim.OutEvent) []sim.OutEvent {
				return rs.HandleTacticalUse(slot, tu, nowMs, events)
			}) {
				s.metrics.DroppedInbox.Add(1)
			}

		case proto.MsgEquip:
			eq, err := proto.DecodeEquip(payload)
			if err != nil {
				s.metrics.InvalidRequests.Add(1)
				return
			}
			if !runner.Enqueue(func(rs *sim.RoomState, nowMs int64) {
				rs.HandleEquip(slot, eq.WeaponIdx, nowMs)
			}) {
				s.metrics.DroppedInbox.Add(1)
			}

		case proto.MsgReload:
			if len(payload) != 0 {
				s.metrics.InvalidRequests.Add(1)
				return
			}
			if !runner.Enqueue(func(rs *sim.RoomState, nowMs int64) {
				rs.HandleReload(slot, nowMs)
			}) {
				s.metrics.DroppedInbox.Add(1)
			}

		case proto.MsgRespawnRequest:
			if len(payload) != 0 {
				s.metrics.InvalidRequests.Add(1)
				return
			}
			if !runner.EnqueueEvent(func(rs *sim.RoomState, nowMs int64, events []sim.OutEvent) []sim.OutEvent {
				events, _ = rs.HandleRespawnRequest(slot, nowMs, events)
				return events
			}) {
				s.metrics.DroppedInbox.Add(1)
			}

		case proto.MsgLeave:
			if len(payload) != 0 {
				s.metrics.InvalidRequests.Add(1)
				return
			}
			runner.MarkPlayerDisconnected(sess.UserID, now.UnixMilli(), 0)
			if _, deleted := s.sessions.Delete(sess.ID); deleted {
				s.metrics.ActiveSess.Add(-1)
			}

		default:
			s.metrics.InvalidRequests.Add(1)
		}
	}
}

func main() {
	slog.SetDefault(slog.New(slog.NewJSONHandler(os.Stdout, nil)))
	cfg, err := config.Load()
	if err != nil {
		slog.Error("config error", "err", err)
		os.Exit(1)
	}

	var fallbackPEM string
	if cfg.TicketPublicKeyPath != "" {
		if raw, err := os.ReadFile(cfg.TicketPublicKeyPath); err == nil {
			fallbackPEM = string(raw)
		}
	}
	verifier, err := ticket.NewVerifier(cfg.TicketJWKSURL, fallbackPEM)
	if err != nil {
		slog.Error("ticket verifier init failed", "err", err)
		os.Exit(1)
	}

	metrics := &admin.Metrics{}
	metrics.Ready.Store(true)
	poster := &results.Poster{
		BackendURL: cfg.BackendURL,
		ServiceID:  cfg.ServiceID,
		ServiceKey: cfg.ServiceKey,
		OutboxDir:  cfg.OutboxDir,
	}

	adminSrv := &http.Server{Addr: cfg.AdminAddr, Handler: admin.NewMux(metrics, cfg.AdminPprof)}
	go func() {
		if err := adminSrv.ListenAndServe(); err != nil && !errors.Is(err, http.ErrServerClosed) {
			slog.Error("admin server failed", "err", err)
		}
	}()

	udpAddr, err := netip.ParseAddrPort(cfg.UDPAddr)
	if err != nil {
		la, err2 := net.ResolveUDPAddr("udp", cfg.UDPAddr)
		if err2 != nil {
			slog.Error("bad UDP_ADDR", "err", err2)
			os.Exit(1)
		}
		udpAddr = la.AddrPort()
	}

	conn, err := net.ListenUDP("udp", net.UDPAddrFromAddrPort(udpAddr))
	if err != nil {
		slog.Error("UDP listen failed", "err", err)
		os.Exit(1)
	}
	_ = conn.SetReadBuffer(2 << 20)
	_ = conn.SetWriteBuffer(2 << 20)

	ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt, syscall.SIGTERM)
	defer stop()

	go func() {
		<-ctx.Done()
		metrics.Ready.Store(false)
		_ = conn.Close()
	}()

	slog.Info("match-server started", "udp", conn.LocalAddr().String(), "admin", cfg.AdminAddr, "tick_hz", cfg.TickHz)
	srv := newMatchServer(cfg, conn, verifier, poster, metrics)
	srv.serve(ctx)

	drainCtx, cancel := context.WithTimeout(context.Background(), cfg.DrainTimeout)
	defer cancel()
	_ = adminSrv.Shutdown(drainCtx)
}
