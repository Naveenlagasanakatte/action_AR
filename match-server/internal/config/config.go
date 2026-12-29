package config

import (
	"fmt"
	"os"
	"path/filepath"
	"strconv"
	"time"
)

type Config struct {
	AppEnv              string
	UDPAddr             string
	AdminAddr           string
	AdminPprof          bool
	TickHz              int
	MaxRooms            int
	MaxSessions         int
	BackendURL          string
	ServiceID           string
	ServiceKey          string
	TicketJWKSURL       string
	TicketPublicKeyPath string
	OutboxDir           string
	DrainTimeout        time.Duration

	// Tunable gameplay/anticheat constants (initial targets)
	MinRangeM          float64
	MaxEffectiveRangeM float64
	MaxRewindMs        int
	FutureClampMs      int
	MinConfidencePct   uint8
	KillLimit          int
	MatchDurationSec   int
	RespawnDelayMs     int
	SpawnProtectionMs  int
	TrustFlagThreshold int
	TrustShadowThresh  int
	TrustKickThresh    int
}

func Load() (Config, error) {
	c := Config{
		AppEnv:              envStr("APP_ENV", "development"),
		UDPAddr:             envStr("UDP_ADDR", ":7777"),
		AdminAddr:           envStr("ADMIN_ADDR", ":8082"),
		AdminPprof:          envStr("ADMIN_PPROF", "0") == "1",
		TickHz:              clamp(envInt("TICK_HZ", 20), 20, 30),
		MaxRooms:            envInt("MAX_ROOMS", 500),
		MaxSessions:         envInt("MAX_SESSIONS", 3000),
		BackendURL:          envStr("BACKEND_URL", "http://backend-api:8000"),
		ServiceID:           envStr("SERVICE_ID", "match-server"),
		ServiceKey:          envStr("SERVICE_KEY", "dev-hmac-secret-change-in-prod"),
		TicketJWKSURL:       envStr("TICKET_JWKS_URL", "http://backend-api:8000/.well-known/jwks.json"),
		TicketPublicKeyPath: envStr("TICKET_PUBLIC_KEY_PATH", ""),
		OutboxDir:           envStr("OUTBOX_DIR", filepath.Join(os.TempDir(), "lightwars_outbox")),
		DrainTimeout:        time.Duration(envInt("DRAIN_TIMEOUT_S", 15)) * time.Second,
		MinRangeM:           0.8,
		MaxEffectiveRangeM:  15.0,
		MaxRewindMs:         350,
		FutureClampMs:       50,
		MinConfidencePct:    50,
		KillLimit:           20,
		MatchDurationSec:    300,
		RespawnDelayMs:      5000,
		SpawnProtectionMs:   3000,
		TrustFlagThreshold:  70,
		TrustShadowThresh:   40,
		TrustKickThresh:     20,
	}
	if c.AppEnv == "production" {
		if c.ServiceKey == "" || c.ServiceKey == "dev-hmac-secret-change-in-prod" {
			return c, fmt.Errorf("missing production SERVICE_KEY")
		}
		if c.TicketJWKSURL == "" && c.TicketPublicKeyPath == "" {
			return c, fmt.Errorf("missing production TICKET_JWKS_URL or TICKET_PUBLIC_KEY_PATH")
		}
	}
	return c, nil
}

func envStr(k, d string) string {
	if v := os.Getenv(k); v != "" {
		return v
	}
	return d
}

func envInt(k string, d int) int {
	if v := os.Getenv(k); v != "" {
		if n, err := strconv.Atoi(v); err == nil {
			return n
		}
	}
	return d
}

func clamp(v, lo, hi int) int {
	if v < lo {
		return lo
	}
	if v > hi {
		return hi
	}
	return v
}
