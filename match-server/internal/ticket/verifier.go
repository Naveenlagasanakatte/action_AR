package ticket

import (
	"crypto/ed25519"
	"crypto/x509"
	"encoding/base64"
	"encoding/json"
	"encoding/pem"
	"errors"
	"net/http"
	"sync"
	"time"

	"github.com/golang-jwt/jwt/v5"
)

type Claims struct {
	Mid     string   `json:"mid"`
	Room    string   `json:"room"`
	Team    string   `json:"team"`
	Name    string   `json:"name"`
	Mode    string   `json:"mode"`
	Cap     int      `json:"cap"`
	Players int      `json:"players"`
	Lo      []string `json:"lo"`
	jwt.RegisteredClaims
}

type Verifier struct {
	mu          sync.RWMutex
	keys        map[string]ed25519.PublicKey
	jwksURL     string
	lastRefetch time.Time
	httpClient  *http.Client
}

func NewVerifier(jwksURL string, fallbackPEM string) (*Verifier, error) {
	v := &Verifier{
		keys:       make(map[string]ed25519.PublicKey),
		jwksURL:    jwksURL,
		httpClient: &http.Client{Timeout: 3 * time.Second},
	}
	if fallbackPEM != "" {
		pub, err := ParsePEM(fallbackPEM)
		if err != nil {
			return nil, err
		}
		v.keys["ticket-k1"] = pub
	}
	return v, nil
}

func ParsePEM(pemStr string) (ed25519.PublicKey, error) {
	blk, _ := pem.Decode([]byte(pemStr))
	if blk == nil {
		return nil, errors.New("invalid PEM")
	}
	pub, err := x509.ParsePKIXPublicKey(blk.Bytes)
	if err != nil {
		return nil, err
	}
	ed, ok := pub.(ed25519.PublicKey)
	if !ok {
		return nil, errors.New("not Ed25519")
	}
	return ed, nil
}

func (v *Verifier) Verify(tokenStr string, now time.Time) (Claims, error) {
	var claims Claims
	tok, err := jwt.ParseWithClaims(
		tokenStr,
		&claims,
		func(t *jwt.Token) (any, error) {
			if t.Method.Alg() != "EdDSA" {
				return nil, errors.New("unexpected alg")
			}
			kid, _ := t.Header["kid"].(string)
			v.mu.RLock()
			key := v.keys[kid]
			if key == nil && len(v.keys) == 1 {
				for _, k := range v.keys {
					key = k
				}
			}
			v.mu.RUnlock()
			if key == nil && v.jwksURL != "" {
				_ = v.refetchJWKS(now)
				v.mu.RLock()
				key = v.keys[kid]
				v.mu.RUnlock()
			}
			if key == nil {
				return nil, errors.New("unknown kid")
			}
			return key, nil
		},
		jwt.WithValidMethods([]string{"EdDSA"}),
		jwt.WithIssuer("lightwars-api"),
		jwt.WithAudience("lightwars-match"),
		jwt.WithTimeFunc(func() time.Time { return now }),
		jwt.WithLeeway(15*time.Second),
	)
	if err != nil || !tok.Valid {
		return Claims{}, err
	}
	// Backward-compatible defaults for legacy Phase 7 tokens
	if claims.Mode == "" {
		claims.Mode = "ffa"
	}
	if claims.Cap == 0 {
		claims.Cap = 4
	}
	if claims.Players == 0 {
		claims.Players = 2
	}
	if len(claims.Lo) == 0 {
		claims.Lo = []string{"pistol"}
	}
	return claims, nil
}

func (v *Verifier) refetchJWKS(now time.Time) error {
	v.mu.Lock()
	if now.Sub(v.lastRefetch) < time.Minute {
		v.mu.Unlock()
		return nil
	}
	v.lastRefetch = now
	v.mu.Unlock()

	resp, err := v.httpClient.Get(v.jwksURL)
	if err != nil {
		return err
	}
	defer resp.Body.Close()

	var doc struct {
		Keys []struct {
			Kid string `json:"kid"`
			Crv string `json:"crv"`
			X   string `json:"x"`
		} `json:"keys"`
	}
	if err := json.NewDecoder(resp.Body).Decode(&doc); err != nil {
		return err
	}
	v.mu.Lock()
	defer v.mu.Unlock()
	for _, k := range doc.Keys {
		if k.Crv == "Ed25519" {
			raw, err := base64.RawURLEncoding.DecodeString(k.X)
			if err == nil && len(raw) == ed25519.PublicKeySize {
				v.keys[k.Kid] = ed25519.PublicKey(raw)
			}
		}
	}
	return nil
}
