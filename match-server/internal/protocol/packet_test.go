package protocol

import (
	"reflect"
	"testing"
)

func TestPacketRoundTrip_AllMessages(t *testing.T) {
	h := Header{Sequence: 42, Ack: 40, AckBits: 0x00FF}
	msgs := []any{
		JoinMsg{Ticket: "eyJhbGciOiJFZERTQSJ9.abc.def"},
		JoinAckMsg{Accepted: true, PlayerID: "u1", Team: "blue", Reason: ""},
		PlayerStateMsg{PlayerID: "u1", PosX: 1.5, PosY: 0.2, PosZ: 3.4, Yaw: 90, Pitch: -5, ColorR: 200, ColorG: 30, ColorB: 30, ClientTimeMs: 99999},
		ShotClaimMsg{ShooterID: "u1", TargetID: "u2", HitZone: 1, WeaponID: "pistol", ClientTimestampNs: 1234567890, Confidence: 0.88},
		DamageEventMsg{ShooterID: "u1", TargetID: "u2", HitZone: 1, Damage: 30, RemainingHP: 70, RemainingShield: 0, Killed: false},
		RespawnMsg{PlayerID: "u2", SpawnProtectionMs: 2000},
		MatchStateMsg{MatchID: "m1", Phase: 1, RemainingSec: 180, Players: []PlayerSnapshot{{PlayerID: "u1", HP: 100, Shield: 50, Ammo: 12, Kills: 2, Deaths: 0, Alive: true}}},
	}

	for _, orig := range msgs {
		raw, err := EncodeMessage(h, orig)
		if err != nil {
			t.Fatalf("EncodeMessage failed: %v", err)
		}
		gotH, gotM, err := DecodePacket(raw)
		if err != nil {
			t.Fatalf("DecodePacket failed: %v", err)
		}
		if gotH.Sequence != h.Sequence || gotH.Ack != h.Ack || gotH.AckBits != h.AckBits {
			t.Fatalf("header mismatch: %+v vs %+v", gotH, h)
		}
		if !reflect.DeepEqual(gotM, orig) {
			t.Fatalf("payload mismatch: got %+v, want %+v", gotM, orig)
		}
	}
}

func FuzzDecodePacket(f *testing.F) {
	seed, _ := EncodeMessage(Header{Sequence: 1}, ShotClaimMsg{ShooterID: "p1", TargetID: "p2", WeaponID: "smg", Confidence: 0.9})
	f.Add(seed)
	f.Add([]byte{1, 2, 0, 0})
	f.Fuzz(func(t *testing.T, data []byte) {
		_, _, _ = DecodePacket(data)
	})
}
