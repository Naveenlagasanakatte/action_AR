package proto

import "testing"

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

func FuzzDecodePacket(f *testing.F) {
	f.Add(AppendPing(make([]byte, 0, 64), Header{Seq: 1}, Ping{ClientTimeNs: 100}))
	f.Fuzz(func(t *testing.T, data []byte) {
		_, _ = DecodeHeader(data)
	})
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
