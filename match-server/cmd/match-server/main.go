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

	var cookieSecret [32]byte
	_, _ = rand.Read(cookieSecret[:])
	cookies := transport.NewCookieIssuer(cookieSecret)
	unauthBuckets := transport.NewBoundedTokenBuckets()
	sessions := session.NewManager(cfg.MaxSessions)
	metrics := &admin.Metrics{}
	metrics.Ready.Store(true)

	poster := &results.Poster{
		BackendURL: cfg.BackendURL,
		ServiceID:  cfg.ServiceID,
		ServiceKey: cfg.ServiceKey,
		OutboxDir:  "/tmp/lightwars_outbox",
	}

	// Start Admin HTTP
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

	var (
		roomsMu sync.Mutex
		wg      sync.WaitGroup
	)
	rooms := make(map[string]*room.Runner)
	startMs := time.Now().UnixMilli()

	// Idle session reaper: removes expired sessions and marks players disconnected
	// while retaining their roster entries for match-result consistency.
	wg.Add(1)
	go func() {
		defer wg.Done()
		ticker := time.NewTicker(time.Second)
		defer ticker.Stop()
		idleTimeout := time.Duration(session.IdleTimeoutSec) * time.Second
		for {
			select {
			case <-ctx.Done():
				return
			case now := <-ticker.C:
				expired := sessions.ReapIdle(now, idleTimeout)
				if len(expired) == 0 {
					continue
				}
				nowMs := now.UnixMilli()
				cutoffMs := now.Add(-idleTimeout).UnixMilli()
				for _, s := range expired {
					metrics.ActiveSess.Add(-1)
					roomsMu.Lock()
					runner := rooms[s.MatchID]
					roomsMu.Unlock()
					if runner != nil {
						runner.MarkPlayerDisconnected(s.UserID, nowMs, cutoffMs)
					}
				}
			}
		}
	}()

	go func() {
		<-ctx.Done()
		metrics.Ready.Store(false)
		_ = conn.Close()
	}()

	slog.Info("match-server started", "udp", conn.LocalAddr().String(), "admin", cfg.AdminAddr, "tick_hz", cfg.TickHz)
	buf := make([]byte, proto.MaxDatagram)
	outBuf := make([]byte, 0, proto.MaxDatagram)

	for {
		n, peerAddr, err := conn.ReadFromUDPAddrPort(buf)
		if err != nil {
			if ctx.Err() != nil || errors.Is(err, net.ErrClosed) {
				break
			}
			continue
		}
		metrics.PacketsIn.Add(1)
		now := time.Now()
		h, err := proto.DecodeHeader(buf[:n])
		if err != nil {
			if errors.Is(err, proto.ErrBadVersion) {
				rej := proto.AppendReject(outBuf[:0], proto.Header{}, 1)
				if len(rej) <= n {
					_, _ = conn.WriteToUDPAddrPort(rej, peerAddr)
				}
			}
			continue
		}

		payload := buf[proto.HeaderSize:n]
		switch h.Type {
		case proto.MsgPing:
			if p, err := proto.DecodePing(payload); err == nil {
				pong := proto.AppendPong(outBuf[:0], proto.Header{Seq: h.Seq}, proto.Pong{
					ClientTimeNs: p.ClientTimeNs,
					ServerTimeMs: uint32(now.UnixMilli() - startMs),
				})
				_, _ = conn.WriteToUDPAddrPort(pong, peerAddr)
				metrics.PacketsOut.Add(1)
			}
		case proto.MsgHello:
			if n < 512 || !unauthBuckets.Allow(peerAddr.Addr(), 10, 20, now) {
				continue
			}
			c := cookies.Issue(peerAddr, now)
			chal := proto.AppendChallenge(outBuf[:0], proto.Header{}, proto.Challenge{Cookie: c})
			_, _ = conn.WriteToUDPAddrPort(chal, peerAddr)
			metrics.PacketsOut.Add(1)
		case proto.MsgJoin:
			if !unauthBuckets.Allow(peerAddr.Addr(), 10, 20, now) {
				continue
			}
			j, err := proto.DecodeJoin(payload)
			if err != nil {
				continue
			}
			if !cookies.Verify(peerAddr, j.Cookie, now) {
				continue
			}
			claims, err := verifier.Verify(j.Ticket, now)
			if err != nil {
				rej := proto.AppendReject(outBuf[:0], proto.Header{}, 2)
				_, _ = conn.WriteToUDPAddrPort(rej, peerAddr)
				continue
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

			// Authenticated reconnect: enforce NAT migration rate limit when address changes.
			if oldSess, hasOld := sessions.GetByUser(claims.Subject); hasOld && oldSess.MatchID == claims.Mid && oldSess.AddrCopy() != peerAddr {
				if !oldSess.CanMigrateNAT(peerAddr, now) {
					rej := proto.AppendReject(outBuf[:0], proto.Header{}, 3)
					_, _ = conn.WriteToUDPAddrPort(rej, peerAddr)
					continue
				}
			}

			var slot uint8
			var joinErr error
			for attempt := 0; attempt < 2; attempt++ {
				roomsMu.Lock()
				runner, exists := rooms[claims.Mid]
				if !exists || runner.IsClosing() {
					if !exists && len(rooms) >= cfg.MaxRooms {
						roomsMu.Unlock()
						joinErr = room.ErrRoomFull
						break
					}
					mid := claims.Mid
					st := sim.NewRoomStateAt(mid, claims.Mode, claims.Players, cfg, now.UnixNano(), now.UnixMilli())
					newRunner := room.NewRunner(st)
					runner = newRunner
					rooms[mid] = newRunner
					metrics.ActiveRooms.Add(1)
					wg.Add(1)
					go func() {
						defer wg.Done()
						newRunner.Run(ctx, func(ended *sim.RoomState) {
							roomsMu.Lock()
							if rooms[mid] == newRunner {
								delete(rooms, mid)
							}
							roomsMu.Unlock()
							metrics.ActiveRooms.Add(-1)
							if ended.PlayStartMs > 0 {
								_ = poster
							}
						})
					}()
				}
				roomsMu.Unlock()

				joinCtx, cancel := context.WithTimeout(ctx, 250*time.Millisecond)
				slot, joinErr = runner.AddOrReconnectPlayer(joinCtx, claims.Subject, claims.Team, lo[:loCount], now.UnixMilli())
				cancel()
				if !errors.Is(joinErr, room.ErrRoomClosed) {
					break
				}
			}
			if joinErr != nil {
				rej := proto.AppendReject(outBuf[:0], proto.Header{}, 4)
				_, _ = conn.WriteToUDPAddrPort(rej, peerAddr)
				continue
			}

			sess, replaced, ok := sessions.CreateReplacing(claims.Subject, claims.Mid, slot, peerAddr, now)
			if !ok {
				continue
			}
			var teamID uint8
			switch claims.Team {
			case "red":
				teamID = 1
			case "blue":
				teamID = 2
			}
			if !replaced {
				metrics.ActiveSess.Add(1)
			}
			wel := proto.AppendWelcome(outBuf[:0], proto.Header{SessionID: sess.ID, Flags: proto.FlagReliable, Ack: h.Seq}, proto.Welcome{
				SessionID:       sess.ID,
				PlayerSlot:      slot,
				Team:            teamID,
				WeaponTableHash: weapons.TableHash(),
			})
			_, _ = conn.WriteToUDPAddrPort(wel, peerAddr)
			metrics.PacketsOut.Add(1)
		default:
			sess, ok := sessions.Get(h.SessionID)
			if !ok || !sess.ValidatePeerAndAllow(peerAddr, now) {
				continue
			}
			if h.Type == proto.MsgShotClaim {
				if sc, err := proto.DecodeShotClaim(payload); err == nil {
					roomsMu.Lock()
					runner := rooms[sess.MatchID]
					roomsMu.Unlock()
					if runner != nil {
						slot := sess.PlayerSlot
						runner.Enqueue(func(rs *sim.RoomState, nowMs int64) {
							_, _ = rs.HandleShotClaim(slot, sc, nowMs, nowMs, nil)
						})
					}
				}
			}
		}
	}

	drainCtx, cancel := context.WithTimeout(context.Background(), cfg.DrainTimeout)
	defer cancel()
	_ = adminSrv.Shutdown(drainCtx)
	wg.Wait()
}
