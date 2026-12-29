package proto

import (
	"encoding/hex"
	"encoding/json"
	"os"
	"path/filepath"
	"testing"
)

func TestCodec_RoundTripAndZeroAllocs(t *testing.T) {
	buf := make([]byte, 0, MaxDatagram)
	h := Header{Flags: FlagReliable, SessionID: 99, Seq: 65535, Ack: 65534, AckBits: 0x01}
	claim := ShotClaim{ShotSeq: 10, WeaponIdx: 1, TargetID: 2, HitZone: 2, ConfidencePct: 90, DistanceCm: 350, ClientTimestamp: 10000000}

	pkt := AppendShotClaim(buf, h, claim)
	gotH, err := DecodeHeader(pkt)
	if err != nil {
		t.Fatalf("DecodeHeader failed: %v", err)
	}
	gotC, err := DecodeShotClaim(pkt[HeaderSize:])
	if err != nil {
		t.Fatalf("DecodeShotClaim failed: %v", err)
	}
	if gotH.Seq != 65535 || gotC != claim {
		t.Fatalf("roundtrip mismatch: %+v %+v", gotH, gotC)
	}

	if !SeqGreater(0, 65535) || SeqGreater(65535, 0) {
		t.Fatalf("wrap-safe seq comparison failed")
	}

	allocs := testing.AllocsPerRun(100, func() {
		b := AppendShotClaim(buf[:0], h, claim)
		_, _ = DecodeHeader(b)
		_, _ = DecodeShotClaim(b[HeaderSize:])
	})
	if allocs != 0 {
		t.Fatalf("expected 0 allocs/op, got %v", allocs)
	}
}

func FuzzDecodeShotClaim(f *testing.F) {
	f.Add(make([]byte, 18))
	f.Fuzz(func(t *testing.T, data []byte) {
		_, _ = DecodeShotClaim(data)
	})
}

func FuzzDecodePlayerState(f *testing.F) {
	f.Add(make([]byte, 11))
	f.Fuzz(func(t *testing.T, data []byte) {
		_, _ = DecodePlayerState(data)
	})
}

func FuzzDecodeJoin(f *testing.F) {
	var c [32]byte
	for i := range c {
		c[i] = byte(i)
	}
	seed, err := AppendJoin(make([]byte, 0, 128), Header{Seq: 1}, Join{Cookie: c, Ticket: "test-ticket"})
	if err == nil {
		f.Add(seed[HeaderSize:])
	}
	f.Add(make([]byte, 34))
	f.Fuzz(func(t *testing.T, data []byte) {
		_, _ = DecodeJoin(data)
	})
}

func TestCodec_GoldenVectors(t *testing.T) {
	raw, err := os.ReadFile(filepath.Join("..", "..", "..", "docs", "test-vectors", "protocol", "vectors.json"))
	if err != nil {
		t.Fatalf("read vectors.json: %v", err)
	}
	var doc struct {
		Vectors []struct {
			Name string `json:"name"`
			Hex  string `json:"hex"`
		} `json:"vectors"`
	}
	if err := json.Unmarshal(raw, &doc); err != nil {
		t.Fatalf("unmarshal vectors.json: %v", err)
	}
	byName := make(map[string]string, len(doc.Vectors))
	for _, v := range doc.Vectors {
		byName[v.Name] = v.Hex
	}

	buf := make([]byte, 0, MaxDatagram)
	ping := AppendPing(buf[:0], Header{Seq: 1}, Ping{ClientTimeNs: 10_000_000})
	if got := hex.EncodeToString(ping); got != byName["ping"] {
		t.Fatalf("ping mismatch:\ngot:  %s\nwant: %s", got, byName["ping"])
	}

	sc := AppendShotClaim(buf[:0], Header{Flags: FlagReliable, SessionID: 1, Seq: 5, Ack: 4, AckBits: 3}, ShotClaim{
		ShotSeq: 10, WeaponIdx: 0, TargetID: 2, HitZone: 2, ConfidencePct: 90, DistanceCm: 356, ClientTimestamp: 10_000_000,
	})
	if got := hex.EncodeToString(sc); got != byName["shot_claim"] {
		t.Fatalf("shot_claim mismatch:\ngot:  %s\nwant: %s", got, byName["shot_claim"])
	}

	var cookie [32]byte
	for i := range cookie {
		cookie[i] = byte(i)
	}
	join, err := AppendJoin(buf[:0], Header{Seq: 2, Ack: 1}, Join{Cookie: cookie, Ticket: "test-ticket"})
	if err != nil {
		t.Fatalf("AppendJoin: %v", err)
	}
	if got := hex.EncodeToString(join); got != byName["join"] {
		t.Fatalf("join mismatch:\ngot:  %s\nwant: %s", got, byName["join"])
	}
	if _, err := DecodeHeader(join); err != nil {
		t.Fatalf("DecodeHeader(join): %v", err)
	}
	gotJoin, err := DecodeJoin(join[HeaderSize:])
	if err != nil || gotJoin.Cookie != cookie || gotJoin.Ticket != "test-ticket" {
		t.Fatalf("DecodeJoin mismatch: %+v err=%v", gotJoin, err)
	}
}

func TestCodec_JoinAndNewHelpersRoundTrip(t *testing.T) {
	buf := make([]byte, 0, MaxDatagram)
	var cookie [32]byte
	cookie[0] = 0xAA
	cookie[31] = 0x55

	// Join validation errors
	if _, err := AppendJoin(buf[:0], Header{}, Join{Cookie: cookie, Ticket: ""}); err != ErrMalformed {
		t.Fatalf("expected ErrMalformed for empty ticket, got %v", err)
	}
	tooLong := make([]byte, MaxDatagram)
	if _, err := AppendJoin(buf[:0], Header{}, Join{Cookie: cookie, Ticket: string(tooLong)}); err != ErrTooLarge {
		t.Fatalf("expected ErrTooLarge, got %v", err)
	}
	if _, err := DecodeJoin(make([]byte, 33)); err != ErrMalformed {
		t.Fatalf("expected ErrMalformed for short join, got %v", err)
	}
	zeroLen := make([]byte, 34)
	if _, err := DecodeJoin(zeroLen); err != ErrMalformed {
		t.Fatalf("expected ErrMalformed for zero ticketLen, got %v", err)
	}
	valid, err := AppendJoin(buf[:0], Header{Seq: 3}, Join{Cookie: cookie, Ticket: "abc"})
	if err != nil {
		t.Fatalf("AppendJoin: %v", err)
	}
	trailing := append(append([]byte{}, valid[HeaderSize:]...), 0xFF)
	if _, err := DecodeJoin(trailing); err != ErrTrailingBytes {
		t.Fatalf("expected ErrTrailingBytes, got %v", err)
	}

	// Respawn
	rp := AppendRespawn(buf[:0], Header{Seq: 4}, Respawn{PlayerID: 2, SpawnProtectionMs: 3000})
	if h, err := DecodeHeader(rp); err != nil || h.Type != MsgRespawn || h.Flags&FlagReliable == 0 {
		t.Fatalf("respawn header failed: %+v err=%v", h, err)
	}
	if got, err := DecodeRespawn(rp[HeaderSize:]); err != nil || got.PlayerID != 2 || got.SpawnProtectionMs != 3000 {
		t.Fatalf("respawn payload failed: %+v err=%v", got, err)
	}

	// Equip
	ep := AppendEquip(buf[:0], Header{Seq: 5}, Equip{WeaponIdx: 2})
	if h, err := DecodeHeader(ep); err != nil || h.Type != MsgEquip || h.Flags&FlagReliable == 0 {
		t.Fatalf("equip header failed: %+v err=%v", h, err)
	}
	if got, err := DecodeEquip(ep[HeaderSize:]); err != nil || got.WeaponIdx != 2 {
		t.Fatalf("equip payload failed: %+v err=%v", got, err)
	}

	// Kick
	kp := AppendKick(buf[:0], Header{Seq: 6}, Kick{Reason: 3})
	if h, err := DecodeHeader(kp); err != nil || h.Type != MsgKick || h.Flags&FlagReliable == 0 {
		t.Fatalf("kick header failed: %+v err=%v", h, err)
	}
	if got, err := DecodeKick(kp[HeaderSize:]); err != nil || got.Reason != 3 {
		t.Fatalf("kick payload failed: %+v err=%v", got, err)
	}
}
