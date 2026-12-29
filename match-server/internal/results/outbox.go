package results

import (
	"bytes"
	"context"
	"crypto/hmac"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"net/http"
	"os"
	"path/filepath"
	"strconv"
	"strings"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/sim"
)

const (
	DefaultMaxAttempts = 4
	DefaultBaseBackoff = 200 * time.Millisecond
	DefaultMaxBackoff  = 30 * time.Second
)

type PlayerResult struct {
	UserID     string `json:"user_id"`
	TeamID     string `json:"team_id"`
	Kills      int    `json:"kills"`
	Deaths     int    `json:"deaths"`
	ShotsFired int    `json:"shots_fired"`
	ShotsHit   int    `json:"shots_hit"`
	Flagged    bool   `json:"flagged"`
}

// MatchResult matches FastAPI InternalMatchResultRequest (extra="forbid").
type MatchResult struct {
	MatchID    string         `json:"-"`
	StartedAt  string         `json:"started_at"`
	EndedAt    string         `json:"ended_at"`
	WinnerTeam *string        `json:"winner_team"`
	Players    []PlayerResult `json:"players"`
}

type Poster struct {
	BackendURL  string
	ServiceID   string
	ServiceKey  string
	OutboxDir   string
	HTTP        *http.Client
	NowFunc     func() time.Time
	MaxAttempts int
	BaseBackoff time.Duration
	MaxBackoff  time.Duration
}

// SignHMAC computes hex(HMAC-SHA256(serviceKey, "<timestamp>.<rawBody>")).
func SignHMAC(serviceKey, timestampStr string, rawBody []byte) string {
	m := hmac.New(sha256.New, []byte(serviceKey))
	m.Write([]byte(timestampStr))
	m.Write([]byte("."))
	m.Write(rawBody)
	return hex.EncodeToString(m.Sum(nil))
}

func (p *Poster) now() time.Time {
	if p.NowFunc != nil {
		return p.NowFunc()
	}
	return time.Now()
}

func (p *Poster) maxAttempts() int {
	if p.MaxAttempts > 0 {
		return p.MaxAttempts
	}
	return DefaultMaxAttempts
}

func (p *Poster) baseBackoff() time.Duration {
	if p.BaseBackoff > 0 {
		return p.BaseBackoff
	}
	return DefaultBaseBackoff
}

func (p *Poster) maxBackoff() time.Duration {
	if p.MaxBackoff > 0 {
		return p.MaxBackoff
	}
	return DefaultMaxBackoff
}

func validMatchID(matchID string) bool {
	return matchID != "" &&
		!strings.ContainsAny(matchID, `/\`) &&
		!strings.Contains(matchID, "..") &&
		!strings.ContainsRune(matchID, 0)
}

// BuildMatchResult constructs a deterministic, validated MatchResult from authoritative RoomState.
// Disconnected players are retained so roster and match statistics stay consistent.
func BuildMatchResult(rs *sim.RoomState) (MatchResult, error) {
	if rs == nil {
		return MatchResult{}, errors.New("nil room state")
	}
	if !validMatchID(rs.MatchID) {
		return MatchResult{}, fmt.Errorf("invalid match id %q", rs.MatchID)
	}
	if rs.PlayStartMs <= 0 || rs.EndedAtMs < rs.PlayStartMs {
		return MatchResult{}, fmt.Errorf("invalid match timestamps: start=%d end=%d", rs.PlayStartMs, rs.EndedAtMs)
	}
	if rs.PlayerCount <= 0 {
		return MatchResult{}, errors.New("match has no players")
	}

	var winner *string
	if rs.Mode == "teams" && (rs.WinnerTeam == "red" || rs.WinnerTeam == "blue") {
		w := rs.WinnerTeam
		winner = &w
	}

	players := make([]PlayerResult, 0, rs.PlayerCount)
	for i := 0; i < rs.PlayerCount; i++ {
		pl := &rs.Players[i]
		team := pl.Team
		if team == "" {
			team = "none"
		}
		players = append(players, PlayerResult{
			UserID:     pl.UserID,
			TeamID:     team,
			Kills:      pl.Kills,
			Deaths:     pl.Deaths,
			ShotsFired: pl.ShotsFired,
			ShotsHit:   pl.ShotsHit,
			Flagged:    pl.Trust.Flagged,
		})
	}

	res := MatchResult{
		MatchID:    rs.MatchID,
		StartedAt:  time.UnixMilli(rs.PlayStartMs).UTC().Format(time.RFC3339Nano),
		EndedAt:    time.UnixMilli(rs.EndedAtMs).UTC().Format(time.RFC3339Nano),
		WinnerTeam: winner,
		Players:    players,
	}
	if err := res.Validate(); err != nil {
		return MatchResult{}, err
	}
	return res, nil
}

// Validate checks payload invariants before persistence or posting.
func (r MatchResult) Validate() error {
	if !validMatchID(r.MatchID) {
		return fmt.Errorf("invalid match id %q", r.MatchID)
	}
	if r.StartedAt == "" || r.EndedAt == "" {
		return errors.New("missing started_at or ended_at")
	}
	start, err := time.Parse(time.RFC3339Nano, r.StartedAt)
	if err != nil {
		return fmt.Errorf("invalid started_at: %w", err)
	}
	end, err := time.Parse(time.RFC3339Nano, r.EndedAt)
	if err != nil {
		return fmt.Errorf("invalid ended_at: %w", err)
	}
	if end.Before(start) {
		return errors.New("ended_at precedes started_at")
	}
	if len(r.Players) == 0 {
		return errors.New("result must include at least one player")
	}
	seen := make(map[string]struct{}, len(r.Players))
	for _, p := range r.Players {
		if p.UserID == "" || p.TeamID == "" {
			return errors.New("player missing user_id or team_id")
		}
		if _, dup := seen[p.UserID]; dup {
			return fmt.Errorf("duplicate player user_id %q", p.UserID)
		}
		seen[p.UserID] = struct{}{}
		if p.Kills < 0 || p.Deaths < 0 || p.ShotsFired < 0 || p.ShotsHit < 0 {
			return fmt.Errorf("negative stats for player %q", p.UserID)
		}
		if p.ShotsHit > p.ShotsFired {
			return fmt.Errorf("shots_hit > shots_fired for player %q", p.UserID)
		}
	}
	return nil
}

// Persist atomically writes res to OutboxDir/<matchID>.json via temp file + fsync + rename.
// If the outbox file already exists, it preserves the existing entry and returns its bytes
// without overwriting (preventing duplicate logical results).
func (p *Poster) Persist(res MatchResult) (string, []byte, error) {
	if err := res.Validate(); err != nil {
		return "", nil, err
	}
	raw, err := json.Marshal(res)
	if err != nil {
		return "", nil, err
	}
	if p.OutboxDir == "" {
		return "", raw, nil
	}
	if err := os.MkdirAll(p.OutboxDir, 0755); err != nil {
		return "", nil, fmt.Errorf("mkdir outbox: %w", err)
	}
	finalPath := filepath.Join(p.OutboxDir, res.MatchID+".json")
	if existing, err := os.ReadFile(finalPath); err == nil {
		return finalPath, existing, nil
	}

	tmp, err := os.CreateTemp(p.OutboxDir, res.MatchID+".*.tmp")
	if err != nil {
		return "", nil, fmt.Errorf("create temp outbox file: %w", err)
	}
	tmpPath := tmp.Name()
	cleanup := func() {
		_ = tmp.Close()
		_ = os.Remove(tmpPath)
	}

	if _, err := tmp.Write(raw); err != nil {
		cleanup()
		return "", nil, fmt.Errorf("write temp outbox file: %w", err)
	}
	if err := tmp.Sync(); err != nil {
		cleanup()
		return "", nil, fmt.Errorf("sync temp outbox file: %w", err)
	}
	if err := tmp.Close(); err != nil {
		_ = os.Remove(tmpPath)
		return "", nil, fmt.Errorf("close temp outbox file: %w", err)
	}
	if err := os.Rename(tmpPath, finalPath); err != nil {
		_ = os.Remove(tmpPath)
		if existing, rerr := os.ReadFile(finalPath); rerr == nil {
			return finalPath, existing, nil
		}
		return "", nil, fmt.Errorf("rename outbox file: %w", err)
	}
	return finalPath, raw, nil
}

// DeliverPersisted posts an already-persisted raw payload and removes outboxFile only on 2xx.
func (p *Poster) DeliverPersisted(ctx context.Context, matchID string, raw []byte, outboxFile string) error {
	if err := p.postWithRetry(ctx, matchID, raw); err != nil {
		return err
	}
	if outboxFile != "" {
		if err := os.Remove(outboxFile); err != nil && !errors.Is(err, os.ErrNotExist) {
			return fmt.Errorf("remove delivered outbox file: %w", err)
		}
	}
	return nil
}

// EnqueueAndSend validates, durably persists, posts with fresh HMAC timestamps per retry,
// and deletes the outbox file only after confirmed 2xx success.
func (p *Poster) EnqueueAndSend(ctx context.Context, res MatchResult, _ time.Time) error {
	outboxFile, raw, err := p.Persist(res)
	if err != nil {
		return err
	}
	return p.DeliverPersisted(ctx, res.MatchID, raw, outboxFile)
}

// ReplayOutbox scans OutboxDir for pending *.json files, quarantines corrupt entries
// to *.corrupt without crashing, and attempts delivery for valid entries.
func (p *Poster) ReplayOutbox(ctx context.Context) (sent int, failed int, quarantined int) {
	if p.OutboxDir == "" {
		return 0, 0, 0
	}
	entries, err := os.ReadDir(p.OutboxDir)
	if err != nil {
		return 0, 0, 0
	}
	for _, entry := range entries {
		if entry.IsDir() || !strings.HasSuffix(entry.Name(), ".json") {
			continue
		}
		matchID := strings.TrimSuffix(entry.Name(), ".json")
		path := filepath.Join(p.OutboxDir, entry.Name())
		raw, err := os.ReadFile(path)
		if err != nil {
			failed++
			continue
		}
		var res MatchResult
		if err := json.Unmarshal(raw, &res); err != nil {
			_ = os.Rename(path, path+".corrupt")
			quarantined++
			continue
		}
		res.MatchID = matchID
		if err := res.Validate(); err != nil {
			_ = os.Rename(path, path+".corrupt")
			quarantined++
			continue
		}
		if err := p.DeliverPersisted(ctx, matchID, raw, path); err != nil {
			failed++
			continue
		}
		sent++
	}
	return sent, failed, quarantined
}

func isRetryableStatus(status int) bool {
	return status == http.StatusRequestTimeout ||
		status == http.StatusTooManyRequests ||
		status >= 500
}

func (p *Poster) postWithRetry(ctx context.Context, matchID string, raw []byte) error {
	client := p.HTTP
	if client == nil {
		client = &http.Client{Timeout: 5 * time.Second}
	}
	attempts := p.maxAttempts()
	backoff := p.baseBackoff()
	maxBackoff := p.maxBackoff()
	var lastErr error

	for attempt := 0; attempt < attempts; attempt++ {
		// Always regenerate timestamp and HMAC signature per attempt so retries stay valid.
		ts := strconv.FormatInt(p.now().Unix(), 10)
		sig := SignHMAC(p.ServiceKey, ts, raw)
		req, err := http.NewRequestWithContext(
			ctx,
			http.MethodPost,
			fmt.Sprintf("%s/internal/matches/%s/result", strings.TrimRight(p.BackendURL, "/"), matchID),
			bytes.NewReader(raw),
		)
		if err != nil {
			return err
		}
		req.Header.Set("Content-Type", "application/json")
		req.Header.Set("X-Service-Id", p.ServiceID)
		req.Header.Set("X-Timestamp", ts)
		req.Header.Set("X-Signature", sig)

		resp, err := client.Do(req)
		if err == nil {
			status := resp.StatusCode
			_ = resp.Body.Close()
			if status >= 200 && status < 300 {
				return nil
			}
			lastErr = fmt.Errorf("backend returned HTTP %d for match %s", status, matchID)
			if !isRetryableStatus(status) {
				return lastErr
			}
		} else {
			lastErr = err
		}

		if attempt == attempts-1 {
			break
		}
		timer := time.NewTimer(backoff)
		select {
		case <-ctx.Done():
			timer.Stop()
			return ctx.Err()
		case <-timer.C:
		}
		if backoff < maxBackoff {
			backoff *= 2
			if backoff > maxBackoff {
				backoff = maxBackoff
			}
		}
	}
	return fmt.Errorf("failed posting result for match %s after %d attempts: %w", matchID, attempts, lastErr)
}
