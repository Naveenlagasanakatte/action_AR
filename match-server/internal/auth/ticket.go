package auth

import (
	"crypto/ed25519"
	"crypto/x509"
	"encoding/base64"
	"encoding/json"
	"encoding/pem"
	"errors"
	"strings"
	"time"
)

var (
	ErrInvalidTicket = errors.New("invalid match ticket")
	ErrExpiredTicket = errors.New("match ticket expired")
)

type TicketClaims struct {
	Iss  string `json:"iss"`
	Aud  string `json:"aud"`
	Sub  string `json:"sub"`
	Mid  string `json:"mid"`
	Room string `json:"room"`
	Team string `json:"team"`
	Name string `json:"name"`
	Jti  string `json:"jti"`
	Iat  int64  `json:"iat"`
	Exp  int64  `json:"exp"`
}

func ParseEd25519PublicKeyPEM(pemStr string) (ed25519.PublicKey, error) {
	block, _ := pem.Decode([]byte(pemStr))
	if block == nil {
		return nil, errors.New("invalid PEM block")
	}
	pub, err := x509.ParsePKIXPublicKey(block.Bytes)
	if err != nil {
		return nil, err
	}
	edPub, ok := pub.(ed25519.PublicKey)
	if !ok {
		return nil, errors.New("not an Ed25519 public key")
	}
	return edPub, nil
}

func VerifyMatchTicket(token string, pub ed25519.PublicKey, now time.Time) (TicketClaims, error) {
	parts := strings.Split(token, ".")
	if len(parts) != 3 {
		return TicketClaims{}, ErrInvalidTicket
	}

	hdrBytes, err := base64.RawURLEncoding.DecodeString(parts[0])
	if err != nil {
		return TicketClaims{}, ErrInvalidTicket
	}
	var hdr struct {
		Alg string `json:"alg"`
	}
	if err := json.Unmarshal(hdrBytes, &hdr); err != nil || hdr.Alg != "EdDSA" {
		return TicketClaims{}, ErrInvalidTicket
	}

	sig, err := base64.RawURLEncoding.DecodeString(parts[2])
	if err != nil {
		return TicketClaims{}, ErrInvalidTicket
	}

	signingInput := []byte(parts[0] + "." + parts[1])
	if !ed25519.Verify(pub, signingInput, sig) {
		return TicketClaims{}, ErrInvalidTicket
	}

	payloadBytes, err := base64.RawURLEncoding.DecodeString(parts[1])
	if err != nil {
		return TicketClaims{}, ErrInvalidTicket
	}
	var claims TicketClaims
	if err := json.Unmarshal(payloadBytes, &claims); err != nil {
		return TicketClaims{}, ErrInvalidTicket
	}

	if claims.Iss != "lightwars-api" || claims.Aud != "lightwars-match" || claims.Sub == "" || claims.Mid == "" {
		return TicketClaims{}, ErrInvalidTicket
	}
	if now.Unix() > claims.Exp+15 {
		return TicketClaims{}, ErrExpiredTicket
	}
	return claims, nil
}
