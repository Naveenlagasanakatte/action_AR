package proto

import (
	"encoding/binary"
	"errors"
)

const (
	Magic        uint16 = 0x4C57
	Version      uint8  = 1
	HeaderSize          = 23
	MaxDatagram         = 1200
	FlagReliable uint8  = 1 << 0
)

type MsgType uint8

const (
	MsgHello          MsgType = 1
	MsgChallenge      MsgType = 2
	MsgJoin           MsgType = 3
	MsgWelcome        MsgType = 4
	MsgReject         MsgType = 5
	MsgPing           MsgType = 6
	MsgPong           MsgType = 7
	MsgPlayerState    MsgType = 8
	MsgShotClaim      MsgType = 9
	MsgShotAck        MsgType = 10
	MsgDamageEvent    MsgType = 11
	MsgRespawn        MsgType = 12
	MsgRespawnRequest MsgType = 13
	MsgReload         MsgType = 14
	MsgEquip          MsgType = 15
	MsgMatchState     MsgType = 16
	MsgLeave          MsgType = 17
	MsgKick           MsgType = 18
	MsgTacticalUse    MsgType = 19
	MsgTacticalEvent  MsgType = 20
)

var (
	ErrTooShort      = errors.New("packet too short")
	ErrTooLarge      = errors.New("packet exceeds 1200 bytes")
	ErrBadMagic      = errors.New("bad magic")
	ErrBadVersion    = errors.New("bad version")
	ErrUnknownType   = errors.New("unknown message type")
	ErrMalformed     = errors.New("malformed payload")
	ErrTrailingBytes = errors.New("trailing bytes")
)

type Header struct {
	Magic      uint16
	Version    uint8
	Type       MsgType
	Flags      uint8
	SessionID  uint64
	Seq        uint16
	Ack        uint16
	AckBits    uint32
	PayloadLen uint16
}

type Ping struct{ ClientTimeNs uint64 }
type Pong struct {
	ClientTimeNs uint64
	ServerTimeMs uint32
}

type Challenge struct {
	Cookie [32]byte
}

type Join struct {
	Cookie [32]byte
	Ticket string
}

type Welcome struct {
	SessionID       uint64
	PlayerSlot      uint8
	Team            uint8
	WeaponTableHash uint32
}

type Reject struct {
	Reason uint8
}

type PlayerState struct {
	PosX, PosY, PosZ int16  // cm in shared AR frame
	Yaw, Pitch       uint16 // quantized [0..65535]
	Flags            uint8  // bit0=aiming, bit1=reloading
}

type ShotClaim struct {
	ShotSeq         uint32
	WeaponIdx       uint8
	TargetID        uint8 // 0 = miss / no target
	HitZone         uint8 // 0=None, 1=Body, 2=Head
	ConfidencePct   uint8 // 0..100
	DistanceCm      uint16
	ClientTimestamp uint64 // monotonic ns
}

type ShotAck struct {
	ShotSeq       uint32
	Result        uint8 // 0=Accepted,1=Missed,2=Rejected,3=Throttled,4=FriendlyFire
	RemainingAmmo uint16
}

type DamageEvent struct {
	ShooterID       uint8
	TargetID        uint8
	HitZone         uint8
	Damage          uint16
	RemainingHP     uint16
	RemainingShield uint16
	Killed          uint8
}

type Respawn struct {
	PlayerID          uint8
	SpawnProtectionMs uint16
}

type Equip struct {
	WeaponIdx uint8
}

type Kick struct {
	Reason uint8
}

type TacticalUse struct {
	TacticalIdx uint8  // 0=emp_grenade, 1=rocket, 2=shield_boost
	AimYaw      uint16 // quantized [0..65535]
}

type TacticalEvent struct {
	CasterSlot   uint8
	TacticalIdx  uint8
	Result       uint8 // 0=Activated, 1=Cooldown, 2=NoCharge, 3=Invalid
	CooldownMs   uint16
	Magnitude    uint16
	AffectedSlot uint8
}

type MatchPlayerSnap struct {
	Slot   uint8
	HP     uint16
	Shield uint16
	Ammo   uint16
	Kills  uint16
	Deaths uint16
	Alive  uint8
}

type MatchState struct {
	Phase        uint8
	RemainingSec uint16
	PlayerCount  uint8
	Players      [8]MatchPlayerSnap
}

func SeqGreater(a, b uint16) bool {
	return (a > b && a-b <= 32768) || (a < b && b-a > 32768)
}

func EncodeHeader(dst []byte, h Header) int {
	binary.LittleEndian.PutUint16(dst[0:2], Magic)
	dst[2] = Version
	dst[3] = uint8(h.Type)
	dst[4] = h.Flags
	binary.LittleEndian.PutUint64(dst[5:13], h.SessionID)
	binary.LittleEndian.PutUint16(dst[13:15], h.Seq)
	binary.LittleEndian.PutUint16(dst[15:17], h.Ack)
	binary.LittleEndian.PutUint32(dst[17:21], h.AckBits)
	binary.LittleEndian.PutUint16(dst[21:23], h.PayloadLen)
	return HeaderSize
}

func DecodeHeader(src []byte) (Header, error) {
	if len(src) > MaxDatagram {
		return Header{}, ErrTooLarge
	}
	if len(src) < HeaderSize {
		return Header{}, ErrTooShort
	}
	h := Header{
		Magic:      binary.LittleEndian.Uint16(src[0:2]),
		Version:    src[2],
		Type:       MsgType(src[3]),
		Flags:      src[4],
		SessionID:  binary.LittleEndian.Uint64(src[5:13]),
		Seq:        binary.LittleEndian.Uint16(src[13:15]),
		Ack:        binary.LittleEndian.Uint16(src[15:17]),
		AckBits:    binary.LittleEndian.Uint32(src[17:21]),
		PayloadLen: binary.LittleEndian.Uint16(src[21:23]),
	}
	if h.Magic != Magic {
		return Header{}, ErrBadMagic
	}
	if h.Version != Version {
		return Header{}, ErrBadVersion
	}
	if HeaderSize+int(h.PayloadLen) != len(src) {
		return Header{}, ErrTrailingBytes
	}
	return h, nil
}

func AppendPing(dst []byte, h Header, m Ping) []byte {
	h.Type = MsgPing
	h.PayloadLen = 8
	off := len(dst)
	dst = dst[:off+HeaderSize+8]
	EncodeHeader(dst[off:], h)
	binary.LittleEndian.PutUint64(dst[off+HeaderSize:], m.ClientTimeNs)
	return dst
}

func DecodePing(p []byte) (Ping, error) {
	if len(p) != 8 {
		return Ping{}, ErrMalformed
	}
	return Ping{ClientTimeNs: binary.LittleEndian.Uint64(p)}, nil
}

func AppendPong(dst []byte, h Header, m Pong) []byte {
	h.Type = MsgPong
	h.PayloadLen = 12
	off := len(dst)
	dst = dst[:off+HeaderSize+12]
	EncodeHeader(dst[off:], h)
	binary.LittleEndian.PutUint64(dst[off+HeaderSize:], m.ClientTimeNs)
	binary.LittleEndian.PutUint32(dst[off+HeaderSize+8:], m.ServerTimeMs)
	return dst
}

func DecodePong(p []byte) (Pong, error) {
	if len(p) != 12 {
		return Pong{}, ErrMalformed
	}
	return Pong{
		ClientTimeNs: binary.LittleEndian.Uint64(p[0:8]),
		ServerTimeMs: binary.LittleEndian.Uint32(p[8:12]),
	}, nil
}

func AppendPlayerState(dst []byte, h Header, m PlayerState) []byte {
	h.Type = MsgPlayerState
	h.PayloadLen = 11
	off := len(dst)
	dst = dst[:off+HeaderSize+11]
	EncodeHeader(dst[off:], h)
	b := dst[off+HeaderSize:]
	binary.LittleEndian.PutUint16(b[0:2], uint16(m.PosX))
	binary.LittleEndian.PutUint16(b[2:4], uint16(m.PosY))
	binary.LittleEndian.PutUint16(b[4:6], uint16(m.PosZ))
	binary.LittleEndian.PutUint16(b[6:8], m.Yaw)
	binary.LittleEndian.PutUint16(b[8:10], m.Pitch)
	b[10] = m.Flags
	return dst
}

func DecodePlayerState(p []byte) (PlayerState, error) {
	if len(p) != 11 {
		return PlayerState{}, ErrMalformed
	}
	return PlayerState{
		PosX:  int16(binary.LittleEndian.Uint16(p[0:2])),
		PosY:  int16(binary.LittleEndian.Uint16(p[2:4])),
		PosZ:  int16(binary.LittleEndian.Uint16(p[4:6])),
		Yaw:   binary.LittleEndian.Uint16(p[6:8]),
		Pitch: binary.LittleEndian.Uint16(p[8:10]),
		Flags: p[10],
	}, nil
}

func AppendShotClaim(dst []byte, h Header, m ShotClaim) []byte {
	h.Type = MsgShotClaim
	h.PayloadLen = 18
	off := len(dst)
	dst = dst[:off+HeaderSize+18]
	EncodeHeader(dst[off:], h)
	b := dst[off+HeaderSize:]
	binary.LittleEndian.PutUint32(b[0:4], m.ShotSeq)
	b[4] = m.WeaponIdx
	b[5] = m.TargetID
	b[6] = m.HitZone
	b[7] = m.ConfidencePct
	binary.LittleEndian.PutUint16(b[8:10], m.DistanceCm)
	binary.LittleEndian.PutUint64(b[10:18], m.ClientTimestamp)
	return dst
}

func DecodeShotClaim(p []byte) (ShotClaim, error) {
	if len(p) != 18 {
		return ShotClaim{}, ErrMalformed
	}
	return ShotClaim{
		ShotSeq:         binary.LittleEndian.Uint32(p[0:4]),
		WeaponIdx:       p[4],
		TargetID:        p[5],
		HitZone:         p[6],
		ConfidencePct:   p[7],
		DistanceCm:      binary.LittleEndian.Uint16(p[8:10]),
		ClientTimestamp: binary.LittleEndian.Uint64(p[10:18]),
	}, nil
}

func AppendShotAck(dst []byte, h Header, m ShotAck) []byte {
	h.Type = MsgShotAck
	h.PayloadLen = 7
	off := len(dst)
	dst = dst[:off+HeaderSize+7]
	EncodeHeader(dst[off:], h)
	b := dst[off+HeaderSize:]
	binary.LittleEndian.PutUint32(b[0:4], m.ShotSeq)
	b[4] = m.Result
	binary.LittleEndian.PutUint16(b[5:7], m.RemainingAmmo)
	return dst
}

func AppendDamageEvent(dst []byte, h Header, m DamageEvent) []byte {
	h.Type = MsgDamageEvent
	h.PayloadLen = 10
	off := len(dst)
	dst = dst[:off+HeaderSize+10]
	EncodeHeader(dst[off:], h)
	b := dst[off+HeaderSize:]
	b[0] = m.ShooterID
	b[1] = m.TargetID
	b[2] = m.HitZone
	binary.LittleEndian.PutUint16(b[3:5], m.Damage)
	binary.LittleEndian.PutUint16(b[5:7], m.RemainingHP)
	binary.LittleEndian.PutUint16(b[7:9], m.RemainingShield)
	b[9] = m.Killed
	return dst
}

func AppendJoin(dst []byte, h Header, j Join) ([]byte, error) {
	if len(j.Ticket) == 0 {
		return dst, ErrMalformed
	}
	plen := 34 + len(j.Ticket)
	if HeaderSize+plen > MaxDatagram {
		return dst, ErrTooLarge
	}
	h.Type = MsgJoin
	h.Flags |= FlagReliable
	h.PayloadLen = uint16(plen)
	off := len(dst)
	dst = dst[:off+HeaderSize+plen]
	EncodeHeader(dst[off:], h)
	b := dst[off+HeaderSize:]
	copy(b[0:32], j.Cookie[:])
	binary.LittleEndian.PutUint16(b[32:34], uint16(len(j.Ticket)))
	copy(b[34:], j.Ticket)
	return dst, nil
}

func DecodeJoin(p []byte) (Join, error) {
	if len(p) < 34 {
		return Join{}, ErrMalformed
	}
	tLen := int(binary.LittleEndian.Uint16(p[32:34]))
	if tLen == 0 || 34+tLen > len(p) {
		return Join{}, ErrMalformed
	}
	if 34+tLen < len(p) {
		return Join{}, ErrTrailingBytes
	}
	if HeaderSize+len(p) > MaxDatagram {
		return Join{}, ErrTooLarge
	}
	var j Join
	copy(j.Cookie[:], p[0:32])
	j.Ticket = string(p[34 : 34+tLen])
	return j, nil
}

func AppendChallenge(dst []byte, h Header, c Challenge) []byte {
	h.Type = MsgChallenge
	h.PayloadLen = 32
	off := len(dst)
	dst = dst[:off+HeaderSize+32]
	EncodeHeader(dst[off:], h)
	copy(dst[off+HeaderSize:], c.Cookie[:])
	return dst
}

func AppendWelcome(dst []byte, h Header, w Welcome) []byte {
	h.Type = MsgWelcome
	h.PayloadLen = 14
	off := len(dst)
	dst = dst[:off+HeaderSize+14]
	EncodeHeader(dst[off:], h)
	b := dst[off+HeaderSize:]
	binary.LittleEndian.PutUint64(b[0:8], w.SessionID)
	b[8] = w.PlayerSlot
	b[9] = w.Team
	binary.LittleEndian.PutUint32(b[10:14], w.WeaponTableHash)
	return dst
}

func AppendReject(dst []byte, h Header, reason uint8) []byte {
	h.Type = MsgReject
	h.PayloadLen = 1
	off := len(dst)
	dst = dst[:off+HeaderSize+1]
	EncodeHeader(dst[off:], h)
	dst[off+HeaderSize] = reason
	return dst
}

func AppendMatchState(dst []byte, h Header, m MatchState) []byte {
	cnt := int(m.PlayerCount)
	if cnt > 8 {
		cnt = 8
	}
	plen := 4 + cnt*10
	h.Type = MsgMatchState
	h.PayloadLen = uint16(plen)
	off := len(dst)
	dst = dst[:off+HeaderSize+plen]
	EncodeHeader(dst[off:], h)
	b := dst[off+HeaderSize:]
	b[0] = m.Phase
	binary.LittleEndian.PutUint16(b[1:3], m.RemainingSec)
	b[3] = uint8(cnt)
	pos := 4
	for i := 0; i < cnt; i++ {
		p := m.Players[i]
		b[pos] = p.Slot
		binary.LittleEndian.PutUint16(b[pos+1:pos+3], p.HP)
		binary.LittleEndian.PutUint16(b[pos+3:pos+5], p.Shield)
		binary.LittleEndian.PutUint16(b[pos+5:pos+7], p.Ammo)
		binary.LittleEndian.PutUint16(b[pos+7:pos+9], p.Kills)
		b[pos+9] = p.Alive
		pos += 10
	}
	return dst
}

func AppendTacticalUse(dst []byte, h Header, m TacticalUse) []byte {
	h.Type = MsgTacticalUse
	h.Flags |= FlagReliable
	h.PayloadLen = 3
	off := len(dst)
	dst = dst[:off+HeaderSize+3]
	EncodeHeader(dst[off:], h)
	b := dst[off+HeaderSize:]
	b[0] = m.TacticalIdx
	binary.LittleEndian.PutUint16(b[1:3], m.AimYaw)
	return dst
}

func DecodeTacticalUse(p []byte) (TacticalUse, error) {
	if len(p) != 3 {
		return TacticalUse{}, ErrMalformed
	}
	return TacticalUse{
		TacticalIdx: p[0],
		AimYaw:      binary.LittleEndian.Uint16(p[1:3]),
	}, nil
}

func AppendTacticalEvent(dst []byte, h Header, m TacticalEvent) []byte {
	h.Type = MsgTacticalEvent
	h.Flags |= FlagReliable
	h.PayloadLen = 8
	off := len(dst)
	dst = dst[:off+HeaderSize+8]
	EncodeHeader(dst[off:], h)
	b := dst[off+HeaderSize:]
	b[0] = m.CasterSlot
	b[1] = m.TacticalIdx
	b[2] = m.Result
	binary.LittleEndian.PutUint16(b[3:5], m.CooldownMs)
	binary.LittleEndian.PutUint16(b[5:7], m.Magnitude)
	b[7] = m.AffectedSlot
	return dst
}

func DecodeTacticalEvent(p []byte) (TacticalEvent, error) {
	if len(p) != 8 {
		return TacticalEvent{}, ErrMalformed
	}
	return TacticalEvent{
		CasterSlot:   p[0],
		TacticalIdx:  p[1],
		Result:       p[2],
		CooldownMs:   binary.LittleEndian.Uint16(p[3:5]),
		Magnitude:    binary.LittleEndian.Uint16(p[5:7]),
		AffectedSlot: p[7],
	}, nil
}

func AppendRespawn(dst []byte, h Header, m Respawn) []byte {
	h.Type = MsgRespawn
	h.Flags |= FlagReliable
	h.PayloadLen = 3
	off := len(dst)
	dst = dst[:off+HeaderSize+3]
	EncodeHeader(dst[off:], h)
	b := dst[off+HeaderSize:]
	b[0] = m.PlayerID
	binary.LittleEndian.PutUint16(b[1:3], m.SpawnProtectionMs)
	return dst
}

func DecodeRespawn(p []byte) (Respawn, error) {
	if len(p) != 3 {
		return Respawn{}, ErrMalformed
	}
	return Respawn{
		PlayerID:          p[0],
		SpawnProtectionMs: binary.LittleEndian.Uint16(p[1:3]),
	}, nil
}

func AppendEquip(dst []byte, h Header, m Equip) []byte {
	h.Type = MsgEquip
	h.Flags |= FlagReliable
	h.PayloadLen = 1
	off := len(dst)
	dst = dst[:off+HeaderSize+1]
	EncodeHeader(dst[off:], h)
	dst[off+HeaderSize] = m.WeaponIdx
	return dst
}

func DecodeEquip(p []byte) (Equip, error) {
	if len(p) != 1 {
		return Equip{}, ErrMalformed
	}
	return Equip{WeaponIdx: p[0]}, nil
}

func AppendKick(dst []byte, h Header, m Kick) []byte {
	h.Type = MsgKick
	h.Flags |= FlagReliable
	h.PayloadLen = 1
	off := len(dst)
	dst = dst[:off+HeaderSize+1]
	EncodeHeader(dst[off:], h)
	dst[off+HeaderSize] = m.Reason
	return dst
}

func DecodeKick(p []byte) (Kick, error) {
	if len(p) != 1 {
		return Kick{}, ErrMalformed
	}
	return Kick{Reason: p[0]}, nil
}
