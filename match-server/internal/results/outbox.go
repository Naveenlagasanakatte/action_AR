package results

import (
	"bytes"
	"context"
	"crypto/hmac"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"fmt"
	"net/http"
	"os"
	"path/filepath"
	"strconv"
	"time"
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

type MatchResult struct {
	MatchID    string         `json:"-"`
	StartedAt  string         `json:"started_at"`
	EndedAt    string         `json:"ended_at"`
	WinnerTeam *string        `json:"winner_team"`
	Players    []PlayerResult `json:"players"`
}

type Poster struct {
	BackendURL string
	ServiceID  string
	ServiceKey string
	OutboxDir  string
	HTTP       *http.Client
}

func SignHMAC(serviceKey, timestampStr string, rawBody []byte) string {
	m := hmac.New(sha256.New, []byte(serviceKey))
	m.Write([]byte(timestampStr))
	m.Write([]byte("."))
	m.Write(rawBody)
	return hex.EncodeToString(m.Sum(nil))
}

func (p *Poster) EnqueueAndSend(ctx context.Context, res MatchResult, now time.Time) error {
	raw, err := json.Marshal(res)
	if err != nil {
		return err
	}
	var outboxFile string
	if p.OutboxDir != "" {
		_ = os.MkdirAll(p.OutboxDir, 0755)
		outboxFile = filepath.Join(p.OutboxDir, res.MatchID+".json")
		_ = os.WriteFile(outboxFile, raw, 0644)
	}

	if err := p.postWithRetry(ctx, res.MatchID, raw, now); err != nil {
		return err
	}
	if outboxFile != "" {
		_ = os.Remove(outboxFile)
	}
	return nil
}

func (p *Poster) postWithRetry(ctx context.Context, matchID string, raw []byte, now time.Time) error {
	client := p.HTTP
	if client == nil {
		client = &http.Client{Timeout: 5 * time.Second}
	}
	backoff := 200 * time.Millisecond
	for attempt := 0; attempt < 4; attempt++ {
		ts := strconv.FormatInt(now.Unix(), 10)
		sig := SignHMAC(p.ServiceKey, ts, raw)
		req, err := http.NewRequestWithContext(ctx, http.MethodPost, fmt.Sprintf("%s/internal/matches/%s/result", p.BackendURL, matchID), bytes.NewReader(raw))
		if err != nil {
			return err
		}
		req.Header.Set("Content-Type", "application/json")
		req.Header.Set("X-Service-Id", p.ServiceID)
		req.Header.Set("X-Timestamp", ts)
		req.Header.Set("X-Signature", sig)

		resp, err := client.Do(req)
		if err == nil {
			_ = resp.Body.Close()
			if resp.StatusCode >= 200 && resp.StatusCode < 300 {
				return nil
			}
		}
		select {
		case <-ctx.Done():
			return ctx.Err()
		case <-time.After(backoff):
			backoff *= 2
		}
	}
	return fmt.Errorf("failed posting result for match %s after retries", matchID)
}
