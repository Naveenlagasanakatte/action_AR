package main

import (
	"context"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"sync/atomic"
	"testing"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/admin"
	"github.com/lightwars/lightwars/match-server/internal/config"
	"github.com/lightwars/lightwars/match-server/internal/results"
	"github.com/lightwars/lightwars/match-server/internal/room"
	"github.com/lightwars/lightwars/match-server/internal/sim"
)

func TestLifecycle_PersistBeforeRoomDeleteAndAsyncDelivery(t *testing.T) {
	dir := t.TempDir()
	var backendHits atomic.Int64
	backendUp := atomic.Bool{}

	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		backendHits.Add(1)
		if !backendUp.Load() {
			w.WriteHeader(http.StatusServiceUnavailable)
			return
		}
		w.WriteHeader(http.StatusOK)
	}))
	defer srv.Close()

	cfg, _ := config.Load()
	cfg.OutboxDir = dir
	cfg.DrainTimeout = 2 * time.Second
	metrics := &admin.Metrics{}
	poster := &results.Poster{
		BackendURL:  srv.URL,
		ServiceID:   "match-server",
		ServiceKey:  "test-key",
		OutboxDir:   dir,
		MaxAttempts: 2,
		BaseBackoff: 5 * time.Millisecond,
	}
	ms := newMatchServer(cfg, nil, nil, poster, metrics)

	st := sim.NewRoomStateAt("m-life-1", "teams", 2, cfg, 1, 1_767_000_000_000)
	st.Phase = sim.PhasePlaying
	st.PlayStartMs = 1_767_000_010_000
	st.AddOrReconnectPlayer("11111111-1111-1111-1111-111111111111", "red", []uint8{0}, 1_767_000_000_000)
	st.AddOrReconnectPlayer("22222222-2222-2222-2222-222222222222", "blue", []uint8{0}, 1_767_000_000_000)
	st.Players[0].Kills = 3
	st.Players[1].Deaths = 3
	st.EndedAtMs = 1_767_000_120_000
	st.WinnerTeam = "red"

	rn := room.NewRunner(st)
	ms.rooms["m-life-1"] = rn
	metrics.ActiveRooms.Add(1)

	// When backend is down, room entry is STILL freed immediately and outbox file is durably retained.
	ms.onRoomEnded("m-life-1", rn, st)
	ms.roomsMu.Lock()
	_, stillPresent := ms.rooms["m-life-1"]
	ms.roomsMu.Unlock()
	if stillPresent {
		t.Fatal("room entry was not cleaned up after durable persistence")
	}
	if metrics.ActiveRooms.Load() != 0 {
		t.Fatalf("expected ActiveRooms=0, got %d", metrics.ActiveRooms.Load())
	}
	outboxPath := filepath.Join(dir, "m-life-1.json")
	if _, err := os.Stat(outboxPath); err != nil {
		t.Fatalf("expected result persisted in outbox before delivery: %v", err)
	}
	ms.resultWG.Wait()
	if metrics.ResultsFailed.Load() != 1 {
		t.Fatalf("expected ResultsFailed=1 while backend down, got %d", metrics.ResultsFailed.Load())
	}
	if _, err := os.Stat(outboxPath); err != nil {
		t.Fatalf("expected failed result retained in outbox: %v", err)
	}

	// Once backend recovers, ReplayOutbox delivers exactly once and removes file.
	backendUp.Store(true)
	sent, failed, quarantined := poster.ReplayOutbox(context.Background())
	if sent != 1 || failed != 0 || quarantined != 0 {
		t.Fatalf("ReplayOutbox got sent=%d failed=%d quarantined=%d, want 1/0/0", sent, failed, quarantined)
	}
	if _, err := os.Stat(outboxPath); !os.IsNotExist(err) {
		t.Fatalf("expected outbox file removed after successful replay: %v", err)
	}
}
