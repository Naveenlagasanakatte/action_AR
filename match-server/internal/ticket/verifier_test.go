package ticket

import (
	"encoding/json"
	"os"
	"path/filepath"
	"testing"
	"time"
)

func TestVerify_AgainstPhase7Vector(t *testing.T) {
	raw, err := os.ReadFile(filepath.Join("..", "..", "..", "docs", "test-vectors", "match_ticket.json"))
	if err != nil {
		t.Fatalf("read vector: %v", err)
	}
	var vec struct {
		PublicKeyPEM   string `json:"public_key_pem"`
		SampleToken    string `json:"sample_token"`
		ExpectedClaims struct {
			Sub     string   `json:"sub"`
			Mid     string   `json:"mid"`
			Mode    string   `json:"mode"`
			Cap     int      `json:"cap"`
			Players int      `json:"players"`
			Lo      []string `json:"lo"`
			Iat     int64    `json:"iat"`
		} `json:"expected_claims"`
	}
	if err := json.Unmarshal(raw, &vec); err != nil {
		t.Fatalf("unmarshal: %v", err)
	}
	v, err := NewVerifier("", vec.PublicKeyPEM)
	if err != nil {
		t.Fatalf("NewVerifier: %v", err)
	}
	claims, err := v.Verify(vec.SampleToken, time.Unix(vec.ExpectedClaims.Iat+30, 0))
	if err != nil {
		t.Fatalf("Verify failed: %v", err)
	}
	if claims.Mode != vec.ExpectedClaims.Mode || claims.Cap != vec.ExpectedClaims.Cap || claims.Players != vec.ExpectedClaims.Players {
		t.Fatalf("additive claims mismatch: %+v", claims)
	}
}
