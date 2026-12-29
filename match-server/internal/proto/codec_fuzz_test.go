package proto

import "testing"

// FuzzDecodePacket verifies the binary protocol parser never panics on any untrusted UDP datagram.
func FuzzDecodePacket(f *testing.F) {
	f.Add([]byte{0x57, 0x4c, 0x01, 0x06, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 8, 0, 0, 0, 0, 0, 0, 0, 0, 0})
	f.Add([]byte{})
	f.Add([]byte{0x00, 0x00})

	f.Fuzz(func(t *testing.T, data []byte) {
		h, err := DecodeHeader(data)
		if err != nil {
			return
		}
		payload := data[HeaderSize:]
		switch h.Type {
		case MsgPing:
			_, _ = DecodePing(payload)
		case MsgPong:
			_, _ = DecodePong(payload)
		case MsgPlayerState:
			_, _ = DecodePlayerState(payload)
		case MsgShotClaim:
			_, _ = DecodeShotClaim(payload)
		case MsgTacticalUse:
			_, _ = DecodeTacticalUse(payload)
		case MsgJoin:
			_, _ = DecodeJoin(payload)
		case MsgRespawn:
			_, _ = DecodeRespawn(payload)
		case MsgEquip:
			_, _ = DecodeEquip(payload)
		case MsgKick:
			_, _ = DecodeKick(payload)
		case MsgTacticalEvent:
			_, _ = DecodeTacticalEvent(payload)
		}
	})
}
