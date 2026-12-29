package results

import (
	"context"
	"encoding/json"
	"io"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"strconv"
	"strings"
	"sync/atomic"
	"testing"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/config"
	"github.com/lightwars/lightwars/match-server/internal/sim"
)

func TestHMAC_CrossLanguageVector(t *testing.T) {
	const (
		key  = "test-hmac-secret-key"
		ts   = "1767000000"
		body = `{"started_at":"2026-12-29T00:00:00Z","ended_at":"2026-12-29T00:05:00Z","winner_team":null,"players":[{"user_id":"11111111-1111-1111-1111-111111111111","team_id":"none","kills":3,"deaths":1,"shots_fired":10,"shots_hit":5,"flagged":false}]}`
		want = "ce7f6977161ca5e6df87bbfe079d4e6e148e40f064c7dcdca369cd8919b67dd3"
	)
	got := SignHMAC(key, ts, []byte(body))
	if got != want {
		t.Fatalf("HMAC mismatch:\ngot:  %s\nwant: %s", got, want)
	}
	if bad := SignHMAC(key, ts, []byte(body+" ")); bad == want {
		t.Fatal("modified body produced identical HMAC")
	}
}

func TestBuildMatchResult_RetainsDisconnectedAndValidates(t *testing.T) {
	cfg, _ := config.Load()
	rs := sim.NewRoomStateAt("match-uuid-1", "ffa", 2, cfg, 1, 1_700_000_000_000)
	rs.Phase = sim.PhasePlaying
	rs.PlayStartMs = 1_700_000_010_000
	rs.AddOrReconnectPlayer("11111111-1111-1111-1111-111111111111", "none", []uint8{0}, 1_700_000_000_000)
	rs.AddOrReconnectPlayer("22222222-2222-2222-2222-222222222222", "none", []uint8{0}, 1_700_000_000_000)
	rs.Players[0].Kills = 4
	rs.Players[0].ShotsFired = 10
	rs.Players[0].ShotsHit = 5
	rs.Players[1].Deaths = 4
	rs.MarkPlayerDisconnected("22222222-2222-2222-2222-222222222222", 1_700_000_050_000, 0)
	rs.StepTick(1_700_000_400_000, 50, nil) // forces playing end via MatchDurationSec
	if rs.EndedAtMs == 0 {
		rs.EndedAtMs = 1_700_000_400_000
	}

	r1, err := BuildMatchResult(rs)
	if err != nil {
		t.Fatalf("BuildMatchResult failed: %v", err)
	}
	r2, err := BuildMatchResult(rs)
	if err != nil {
		t.Fatalf("BuildMatchResult 2nd call failed: %v", err)
	}
	b1, _ := json.Marshal(r1)
	b2, _ := json.Marshal(r2)
	if string(b1) != string(b2) {
		t.Fatalf("BuildMatchResult not deterministic:\n%s\n%s", b1, b2)
	}
	if r1.WinnerTeam != nil {
		t.Fatalf("expected FFA winner_team nil, got %v", *r1.WinnerTeam)
	}
	if len(r1.Players) != 2 {
		t.Fatalf("expected disconnected player retained (2 players), got %d", len(r1.Players))
	}

	// Invalid stats rejected.
	bad := r1
	bad.Players = []PlayerResult{{UserID: "u1", TeamID: "none", ShotsFired: 2, ShotsHit: 5}}
	if err := bad.Validate(); err == nil {
		t.Fatal("expected shots_hit > shots_fired to be rejected")
	}
	badID := r1
	badID.MatchID = "../escape"
	if err := badID.Validate(); err == nil {
		t.Fatal("expected path-traversal matchID to be rejected")
	}
}

func TestOutbox_AtomicPersistDuplicateAndReplay(t *testing.T) {
	dir := t.TempDir()
	var attempts atomic.Int64
	tsSeen := make([]string, 0, 2)
	var curNow atomic.Int64
	curNow.Store(1_767_000_000)

	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		raw, _ := io.ReadAll(r.Body)
		ts := r.Header.Get("X-Timestamp")
		sig := r.Header.Get("X-Signature")
		want := SignHMAC("sec-key", ts, raw)
		if sig != want {
			t.Errorf("bad HMAC on attempt: got %s want %s", sig, want)
			w.WriteHeader(http.StatusUnauthorized)
			return
		}
		tsSeen = append(tsSeen, ts)
		if attempts.Add(1) == 1 {
			// Advance clock past 60s skew before retry to prove fresh timestamp generation.
			curNow.Store(1_767_000_120)
			w.WriteHeader(http.StatusInternalServerError)
			return
		}
		w.WriteHeader(http.StatusOK)
	}))
	defer srv.Close()

	p := &Poster{
		BackendURL:  srv.URL,
		ServiceID:   "match-server",
		ServiceKey:  "sec-key",
		OutboxDir:   dir,
		NowFunc:     func() time.Time { return time.Unix(curNow.Load(), 0) },
		MaxAttempts: 3,
		BaseBackoff: 5 * time.Millisecond,
		MaxBackoff:  10 * time.Millisecond,
	}

	res := MatchResult{
		MatchID:   "m-retry-1",
		StartedAt: "2026-12-29T00:00:00Z",
		EndedAt:   "2026-12-29T00:05:00Z",
		Players:   []PlayerResult{{UserID: "11111111-1111-1111-1111-111111111111", TeamID: "none", Kills: 1, ShotsFired: 2, ShotsHit: 1}},
	}

	// Duplicate Persist preserves original file without creating .tmp leftovers.
	path1, _, err := p.Persist(res)
	if err != nil {
		t.Fatalf("Persist 1 failed: %v", err)
	}
	resDiff := res
	resDiff.Players = []PlayerResult{{UserID: "11111111-1111-1111-1111-111111111111", TeamID: "none", Kills: 99, ShotsFired: 99, ShotsHit: 99}}
	path2, raw2, err := p.Persist(resDiff)
	if err != nil || path1 != path2 || strings.Contains(string(raw2), "99") {
		t.Fatalf("duplicate Persist should preserve original entry: path1=%s path2=%s raw=%s err=%v", path1, path2, raw2, err)
	}
	entries, _ := os.ReadDir(dir)
	for _, e := range entries {
		if strings.HasSuffix(e.Name(), ".tmp") {
			t.Fatalf("leftover temp file found: %s", e.Name())
		}
	}

	// Deliver retries with a fresh HMAC timestamp and removes outbox file on 200.
	if err := p.EnqueueAndSend(context.Background(), res, time.Unix(1_767_000_000, 0)); err != nil {
		t.Fatalf("EnqueueAndSend failed: %v", err)
	}
	if len(tsSeen) != 2 || tsSeen[0] == tsSeen[1] {
		t.Fatalf("expected fresh timestamp on retry, got %v", tsSeen)
	}
	t1, _ := strconv.ParseInt(tsSeen[0], 10, 64)
	t2, _ := strconv.ParseInt(tsSeen[1], 10, 64)
	if t2-t1 != 120 {
		t.Fatalf("expected retry timestamp delta 120s, got %d", t2-t1)
	}
	if _, err := os.Stat(path1); !os.IsNotExist(err) {
		t.Fatalf("expected delivered outbox file removed, stat err=%v", err)
	}

	// ReplayOutbox recovers valid entry and quarantines corrupt & invalid entries.
	_ = os.WriteFile(filepath.Join(dir, "bad-json.json"), []byte("{not json"), 0644)
	_ = os.WriteFile(filepath.Join(dir, "bad-schema.json"), []byte(`{"started_at":"x","ended_at":"y","players":[]}`), 0644)
	validRes := res
	validRes.MatchID = "m-replay-1"
	if _, _, err := p.Persist(validRes); err != nil {
		t.Fatalf("Persist valid replay entry failed: %v", err)
	}
	sent, failed, quarantined := p.ReplayOutbox(context.Background())
	if sent != 1 || failed != 0 || quarantined != 2 {
		t.Fatalf("ReplayOutbox got sent=%d failed=%d quarantined=%d, want 1/0/2", sent, failed, quarantined)
	}
	if _, err := os.Stat(filepath.Join(dir, "bad-json.json.corrupt")); err != nil {
		t.Fatalf("expected corrupt file quarantined: %v", err)
	}
}

func TestOutbox_FailureRetainsFileAndConfigEnv(t *testing.T) {
	dir := t.TempDir()
	var hits atomic.Int64
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		hits.Add(1)
		w.WriteHeader(http.StatusBadRequest) // non-retryable 4xx
	}))
	defer srv.Close()

	p := &Poster{
		BackendURL:  srv.URL,
		ServiceID:   "match-server",
		ServiceKey:  "sec-key",
		OutboxDir:   dir,
		MaxAttempts: 3,
		BaseBackoff: 5 * time.Millisecond,
	}
	res := MatchResult{
		MatchID:   "m-fail-1",
		StartedAt: "2026-12-29T00:00:00Z",
		EndedAt:   "2026-12-29T00:05:00Z",
		Players:   []PlayerResult{{UserID: "11111111-1111-1111-1111-111111111111", TeamID: "none"}},
	}
	if err := p.EnqueueAndSend(context.Background(), res, time.Now()); err == nil {
		t.Fatal("expected error on HTTP 400")
	}
	if hits.Load() != 1 {
		t.Fatalf("permanent 400 must not retry, got %d hits", hits.Load())
	}
	rejPath := filepath.Join(dir, "m-fail-1.json.rejected")
	if _, err := os.Stat(rejPath); err != nil {
		t.Fatalf("expected permanently rejected entry preserved at %s: %v", rejPath, err)
	}
	if _, err := os.Stat(rejPath + ".reason"); err != nil {
		t.Fatalf("expected .reason sidecar preserved: %v", err)
	}
	// ReplayOutbox must not automatically retry *.rejected indefinitely.
	sent, failed, quarantined := p.ReplayOutbox(context.Background())
	if sent != 0 || failed != 0 || quarantined != 0 || hits.Load() != 1 {
		t.Fatalf("ReplayOutbox retried rejected file: sent=%d failed=%d quarantined=%d hits=%d",
			sent, failed, quarantined, hits.Load())
	}

	// Second rejection for same matchID must NOT overwrite the first *.rejected file.
	if err := p.EnqueueAndSend(context.Background(), res, time.Now()); err == nil {
		t.Fatal("expected error on second HTTP 400")
	}
	entries, _ := os.ReadDir(dir)
	rejCount := 0
	for _, e := range entries {
		if strings.HasSuffix(e.Name(), ".rejected") {
			rejCount++
		}
		if strings.HasSuffix(e.Name(), ".tmp") {
			t.Fatalf("leftover temp file found: %s", e.Name())
		}
	}
	if rejCount != 2 {
		t.Fatalf("expected 2 distinct *.rejected files without overwrite, got %d", rejCount)
	}

	// Destination collision (directory at target) fails safely and cleans up temp file.
	collideDir := t.TempDir()
	_ = os.Mkdir(filepath.Join(collideDir, "m-collide.json"), 0755)
	pc := &Poster{OutboxDir: collideDir}
	resCol := res
	resCol.MatchID = "m-collide"
	if _, _, err := pc.Persist(resCol); err == nil {
		t.Fatal("expected error when destination path is a directory")
	}
	colEntries, _ := os.ReadDir(collideDir)
	for _, e := range colEntries {
		if strings.HasSuffix(e.Name(), ".tmp") {
			t.Fatalf("leftover temp file after collision failure: %s", e.Name())
		}
	}

	t.Setenv("OUTBOX_DIR", dir)
	cfg, err := config.Load()
	if err != nil || cfg.OutboxDir != dir {
		t.Fatalf("OUTBOX_DIR env not respected: got=%q err=%v", cfg.OutboxDir, err)
	}
}
