package main

import (
	"context"
	"crypto/ed25519"
	"errors"
	"log"
	"net"
	"os"
	"os/signal"
	"sync"
	"syscall"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/auth"
	"github.com/lightwars/lightwars/match-server/internal/protocol"
	"github.com/lightwars/lightwars/match-server/internal/reporter"
	"github.com/lightwars/lightwars/match-server/internal/room"
)

func defaultWeapons() map[string]room.WeaponSpec {
	return map[string]room.WeaponSpec{
		"pistol": {WeaponID: "pistol", Damage: 20, FireRateMs: 250, MagSize: 12, ReloadMs: 1200},
		"smg":    {WeaponID: "smg", Damage: 12, FireRateMs: 80, MagSize: 30, ReloadMs: 1800},
		"rocket": {WeaponID: "rocket", Damage: 100, FireRateMs: 1500, MagSize: 1, ReloadMs: 2500},
	}
}

func main() {
	addr := os.Getenv("UDP_ADDR")
	if addr == "" {
		addr = ":7777"
	}

	var pubKey ed25519.PublicKey
	if p := os.Getenv("TICKET_PUBLIC_KEY_PATH"); p != "" {
		if raw, err := os.ReadFile(p); err == nil {
			if k, err := auth.ParseEd25519PublicKeyPEM(string(raw)); err == nil {
				pubKey = k
			}
		}
	}

	rep := &reporter.BackendReporter{
		BaseURL:   envOr("BACKEND_URL", "http://backend-api:8000"),
		ServiceID: envOr("SERVICE_ID", "match-server"),
		Secret:    envOr("MATCH_HMAC_SECRET", "dev-hmac-secret-change-in-prod"),
	}

	conn, err := net.ListenPacket("udp", addr)
	if err != nil {
		log.Fatalf("UDP listen failed: %v", err)
	}
	defer conn.Close()

	ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt, syscall.SIGTERM)
	defer stop()

	var mu sync.Mutex
	rooms := make(map[string]*room.Room)
	peerRoom := make(map[string]string)

	getOrCreateRoom := func(mid string) *room.Room {
		mu.Lock()
		defer mu.Unlock()
		if r, ok := rooms[mid]; ok {
			return r
		}
		r := room.NewRoom(mid, "ffa", 5*time.Minute, defaultWeapons())
		rooms[mid] = r
		go r.Run(ctx, func(ended *room.Room) {
			postCtx, cancel := context.WithTimeout(context.Background(), 5*time.Second)
			defer cancel()
			if err := rep.PostMatchResult(postCtx, ended, time.Now()); err != nil {
				log.Printf("match %s result post error: %v", ended.ID, err)
			}
		})
		return r
	}

	go func() {
		<-ctx.Done()
		_ = conn.Close()
	}()

	log.Printf("match-server (20 Hz binary UDP) listening on %s", conn.LocalAddr().String())
	buf := make([]byte, protocol.MaxPacketSize)
	for {
		n, peer, err := conn.ReadFrom(buf)
		if err != nil {
			if ctx.Err() != nil || errors.Is(err, net.ErrClosed) {
				return
			}
			continue
		}

		_, msg, err := protocol.DecodePacket(buf[:n])
		if err != nil {
			continue
		}
		udpPeer, _ := peer.(*net.UDPAddr)

		switch m := msg.(type) {
		case protocol.JoinMsg:
			if pubKey == nil {
				continue
			}
			claims, err := auth.VerifyMatchTicket(m.Ticket, pubKey, time.Now())
			if err != nil {
				ack, _ := protocol.EncodeMessage(protocol.Header{}, protocol.JoinAckMsg{Accepted: false, Reason: err.Error()})
				_, _ = conn.WriteTo(ack, peer)
				continue
			}
			r := getOrCreateRoom(claims.Mid)
			mu.Lock()
			peerRoom[peer.String()] = claims.Mid
			mu.Unlock()
			r.CmdCh <- func(rm *room.Room) {
				rm.AddPlayer(claims.Sub, claims.Team, "pistol", udpPeer, time.Now())
			}
			ack, _ := protocol.EncodeMessage(protocol.Header{}, protocol.JoinAckMsg{Accepted: true, PlayerID: claims.Sub, Team: claims.Team})
			_, _ = conn.WriteTo(ack, peer)

		case protocol.PlayerStateMsg:
			mu.Lock()
			mid := peerRoom[peer.String()]
			r := rooms[mid]
			mu.Unlock()
			if r != nil {
				ps := m
				r.CmdCh <- func(rm *room.Room) { rm.UpdatePlayerState(ps, time.Now()) }
			}

		case protocol.ShotClaimMsg:
			mu.Lock()
			mid := peerRoom[peer.String()]
			r := rooms[mid]
			mu.Unlock()
			if r != nil {
				sc := m
				r.CmdCh <- func(rm *room.Room) {
					dmg, reason := rm.ValidateAndApplyShot(sc, time.Now())
					if reason == room.RejectNone {
						pkt, _ := protocol.EncodeMessage(protocol.Header{}, dmg)
						for _, pl := range rm.Players {
							if pl.Addr != nil {
								_, _ = conn.WriteTo(pkt, pl.Addr)
							}
						}
					}
				}
			}
		}
	}
}

func envOr(k, d string) string {
	if v := os.Getenv(k); v != "" {
		return v
	}
	return d
}
