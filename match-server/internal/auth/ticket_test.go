package auth

import (
	"encoding/json"
	"os"
	"path/filepath"
	"testing"
	"time"
)

func TestVerifyMatchTicket_AgainstPhase7Vector(t *testing.T) {
	vecPath := filepath.Join("..", "..", "..", "docs", "test-vectors", "match_ticket.json")
	raw, err := os.ReadFile(vecPath)
	if err != nil {
		t.Fatalf("read vector failed: %v", err)
	}

	var vec struct {
		PublicKeyPEM   string       `json:"public_key_pem"`
		SampleToken    string       `json:"sample_token"`
		ExpectedClaims TicketClaims `json:"expected_claims"`
	}
	if err := json.Unmarshal(raw, &vec); err != nil {
		t.Fatalf("unmarshal vector failed: %v", err)
	}

	pub, err := ParseEd25519PublicKeyPEM(vec.PublicKeyPEM)
	if err != nil {
		t.Fatalf("parse PEM failed: %v", err)
	}

	claims, err := VerifyMatchTicket(vec.SampleToken, pub, time.Unix(vec.ExpectedClaims.Iat+60, 0))
	if err != nil {
		t.Fatalf("VerifyMatchTicket failed: %v", err)
	}
	if claims.Sub != vec.ExpectedClaims.Sub || claims.Mid != vec.ExpectedClaims.Mid || claims.Room != vec.ExpectedClaims.Room {
		t.Fatalf("claims mismatch: got %+v, want %+v", claims, vec.ExpectedClaims)
	}

	// Expired ticket must fail
	if _, err := VerifyMatchTicket(vec.SampleToken, pub, time.Unix(vec.ExpectedClaims.Exp+60, 0)); err == nil {
		t.Fatalf("expected expired ticket error")
	}
}
