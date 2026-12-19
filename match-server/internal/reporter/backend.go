package reporter

import (
	"bytes"
	"context"
	"crypto/hmac"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"fmt"
	"net/http"
	"strconv"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/room"
)

type PlayerResultPayload struct {
	UserID     string `json:"user_id"`
	TeamID     string `json:"team_id"`
	Kills      int    `json:"kills"`
	Deaths     int    `json:"deaths"`
	ShotsFired int    `json:"shots_fired"`
	ShotsHit   int    `json:"shots_hit"`
	Flagged    bool   `json:"flagged"`
}

type MatchResultPayload struct {
	StartedAt  string                `json:"started_at"`
	EndedAt    string                `json:"ended_at"`
	WinnerTeam *string               `json:"winner_team"`
	Players    []PlayerResultPayload `json:"players"`
}

type BackendReporter struct {
	BaseURL    string
	ServiceID  string
	Secret     string
	HTTPClient *http.Client
}

func (b *BackendReporter) PostMatchResult(ctx context.Context, r *room.Room, endedAt time.Time) error {
	players := make([]PlayerResultPayload, 0, len(r.Players))
	for _, p := range r.Players {
		players = append(players, PlayerResultPayload{
			UserID:     p.ID,
			TeamID:     p.Team,
			Kills:      p.Kills,
			Deaths:     p.Deaths,
			ShotsFired: p.ShotsFired,
			ShotsHit:   p.ShotsHit,
			Flagged:    p.Flagged,
		})
	}
	body, err := json.Marshal(MatchResultPayload{
		StartedAt: r.StartedAt.UTC().Format(time.RFC3339),
		EndedAt:   endedAt.UTC().Format(time.RFC3339),
		Players:   players,
	})
	if err != nil {
		return err
	}

	ts := strconv.FormatInt(endedAt.Unix(), 10)
	mac := hmac.New(sha256.New, []byte(b.Secret))
	mac.Write([]byte(ts))
	mac.Write([]byte("."))
	mac.Write(body)
	sig := hex.EncodeToString(mac.Sum(nil))

	url := fmt.Sprintf("%s/internal/matches/%s/result", b.BaseURL, r.ID)
	req, err := http.NewRequestWithContext(ctx, http.MethodPost, url, bytes.NewReader(body))
	if err != nil {
		return err
	}
	req.Header.Set("Content-Type", "application/json")
	req.Header.Set("X-Service-Id", b.ServiceID)
	req.Header.Set("X-Timestamp", ts)
	req.Header.Set("X-Signature", sig)

	client := b.HTTPClient
	if client == nil {
		client = &http.Client{Timeout: 5 * time.Second}
	}
	resp, err := client.Do(req)
	if err != nil {
		return err
	}
	defer resp.Body.Close()
	if resp.StatusCode >= 300 {
		return fmt.Errorf("backend result post returned status %d", resp.StatusCode)
	}
	return nil
}
