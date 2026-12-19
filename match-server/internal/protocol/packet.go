package protocol

import (
	"encoding/binary"
	"errors"
	"math"
)

const (
	ProtocolVersion uint8 = 1
	HeaderSize            = 16
	MaxPacketSize         = 1400
)

type MsgType uint8

const (
	MsgJoin        MsgType = 1
	MsgPlayerState MsgType = 2
	MsgShotClaim   MsgType = 3
	MsgDamageEvent MsgType = 4
	MsgRespawn     MsgType = 5
	MsgMatchState  MsgType = 6
	MsgJoinAck     MsgType = 7
)

var (
	ErrPacketTooShort  = errors.New("packet too short")
	ErrBadVersion      = errors.New("unsupported protocol version")
	ErrUnknownMsgType  = errors.New("unknown message type")
	ErrMalformedFields = errors.New("malformed payload fields")
)

type Header struct {
	Version  uint8
	Type     MsgType
	Flags    uint8
	Reserved uint8
	Sequence uint32
	Ack      uint32
	AckBits  uint32
}

type JoinMsg struct {
	Ticket string
}

type JoinAckMsg struct {
	Accepted bool
	PlayerID string
	Team     string
	Reason   string
}

type PlayerStateMsg struct {
	PlayerID     string
	PosX, PosY, PosZ float32
	Yaw, Pitch   float32
	ColorR, ColorG, ColorB uint8
	ClientTimeMs int64
}

type ShotClaimMsg struct {
	ShooterID         string
	TargetID          string
	HitZone           uint8
	WeaponID          string
	ClientTimestampNs int64
	Confidence        float32
}

type DamageEventMsg struct {
	ShooterID       string
	TargetID        string
	HitZone         uint8
	Damage          uint16
	RemainingHP     uint16
	RemainingShield uint16
	Killed          bool
}

type RespawnMsg struct {
	PlayerID          string
	SpawnProtectionMs uint16
}

type PlayerSnapshot struct {
	PlayerID string
	HP       uint16
	Shield   uint16
	Ammo     uint16
	Kills    uint16
	Deaths   uint16
	Alive    bool
}

type MatchStateMsg struct {
	MatchID      string
	Phase        uint8
	RemainingSec uint16
	Players      []PlayerSnapshot
}

func EncodeHeader(buf []byte, h Header) {
	buf[0] = h.Version
	buf[1] = uint8(h.Type)
	buf[2] = h.Flags
	buf[3] = h.Reserved
	binary.BigEndian.PutUint32(buf[4:8], h.Sequence)
	binary.BigEndian.PutUint32(buf[8:12], h.Ack)
	binary.BigEndian.PutUint32(buf[12:16], h.AckBits)
}

func DecodeHeader(buf []byte) (Header, error) {
	if len(buf) < HeaderSize {
		return Header{}, ErrPacketTooShort
	}
	h := Header{
		Version:  buf[0],
		Type:     MsgType(buf[1]),
		Flags:    buf[2],
		Reserved: buf[3],
		Sequence: binary.BigEndian.Uint32(buf[4:8]),
		Ack:      binary.BigEndian.Uint32(buf[8:12]),
		AckBits:  binary.BigEndian.Uint32(buf[12:16]),
	}
	if h.Version != ProtocolVersion {
		return Header{}, ErrBadVersion
	}
	return h, nil
}

func appendStr(b []byte, s string) []byte {
	if len(s) > 1024 {
		s = s[:1024]
	}
	var l [2]byte
	binary.BigEndian.PutUint16(l[:], uint16(len(s)))
	b = append(b, l[:]...)
	return append(b, s...)
}

func readStr(b []byte, off *int) (string, error) {
	if *off+2 > len(b) {
		return "", ErrMalformedFields
	}
	n := int(binary.BigEndian.Uint16(b[*off : *off+2]))
	*off += 2
	if *off+n > len(b) {
		return "", ErrMalformedFields
	}
	s := string(b[*off : *off+n])
	*off += n
	return s, nil
}

func appendF32(b []byte, v float32) []byte {
	var u [4]byte
	binary.BigEndian.PutUint32(u[:], math.Float32bits(v))
	return append(b, u[:]...)
}

func readF32(b []byte, off *int) (float32, error) {
	if *off+4 > len(b) {
		return 0, ErrMalformedFields
	}
	v := math.Float32frombits(binary.BigEndian.Uint32(b[*off : *off+4]))
	*off += 4
	return v, nil
}

func appendI64(b []byte, v int64) []byte {
	var u [8]byte
	binary.BigEndian.PutUint64(u[:], uint64(v))
	return append(b, u[:]...)
}

func readI64(b []byte, off *int) (int64, error) {
	if *off+8 > len(b) {
		return 0, ErrMalformedFields
	}
	v := int64(binary.BigEndian.Uint64(b[*off : *off+8]))
	*off += 8
	return v, nil
}

func appendU16(b []byte, v uint16) []byte {
	var u [2]byte
	binary.BigEndian.PutUint16(u[:], v)
	return append(b, u[:]...)
}

func readU16(b []byte, off *int) (uint16, error) {
	if *off+2 > len(b) {
		return 0, ErrMalformedFields
	}
	v := binary.BigEndian.Uint16(b[*off : *off+2])
	*off += 2
	return v, nil
}

func EncodeMessage(h Header, msg any) ([]byte, error) {
	h.Version = ProtocolVersion
	buf := make([]byte, HeaderSize, 256)
	switch m := msg.(type) {
	case JoinMsg:
		h.Type = MsgJoin
		buf = appendStr(buf, m.Ticket)
	case JoinAckMsg:
		h.Type = MsgJoinAck
		if m.Accepted {
			buf = append(buf, 1)
		} else {
			buf = append(buf, 0)
		}
		buf = appendStr(buf, m.PlayerID)
		buf = appendStr(buf, m.Team)
		buf = appendStr(buf, m.Reason)
	case PlayerStateMsg:
		h.Type = MsgPlayerState
		buf = appendStr(buf, m.PlayerID)
		buf = appendF32(buf, m.PosX)
		buf = appendF32(buf, m.PosY)
		buf = appendF32(buf, m.PosZ)
		buf = appendF32(buf, m.Yaw)
		buf = appendF32(buf, m.Pitch)
		buf = append(buf, m.ColorR, m.ColorG, m.ColorB)
		buf = appendI64(buf, m.ClientTimeMs)
	case ShotClaimMsg:
		h.Type = MsgShotClaim
		buf = appendStr(buf, m.ShooterID)
		buf = appendStr(buf, m.TargetID)
		buf = append(buf, m.HitZone)
		buf = appendStr(buf, m.WeaponID)
		buf = appendI64(buf, m.ClientTimestampNs)
		buf = appendF32(buf, m.Confidence)
	case DamageEventMsg:
		h.Type = MsgDamageEvent
		buf = appendStr(buf, m.ShooterID)
		buf = appendStr(buf, m.TargetID)
		buf = append(buf, m.HitZone)
		buf = appendU16(buf, m.Damage)
		buf = appendU16(buf, m.RemainingHP)
		buf = appendU16(buf, m.RemainingShield)
		if m.Killed {
			buf = append(buf, 1)
		} else {
			buf = append(buf, 0)
		}
	case RespawnMsg:
		h.Type = MsgRespawn
		buf = appendStr(buf, m.PlayerID)
		buf = appendU16(buf, m.SpawnProtectionMs)
	case MatchStateMsg:
		h.Type = MsgMatchState
		buf = appendStr(buf, m.MatchID)
		buf = append(buf, m.Phase)
		buf = appendU16(buf, m.RemainingSec)
		if len(m.Players) > 32 {
			m.Players = m.Players[:32]
		}
		buf = append(buf, uint8(len(m.Players)))
		for _, p := range m.Players {
			buf = appendStr(buf, p.PlayerID)
			buf = appendU16(buf, p.HP)
			buf = appendU16(buf, p.Shield)
			buf = appendU16(buf, p.Ammo)
			buf = appendU16(buf, p.Kills)
			buf = appendU16(buf, p.Deaths)
			if p.Alive {
				buf = append(buf, 1)
			} else {
				buf = append(buf, 0)
			}
		}
	default:
		return nil, ErrUnknownMsgType
	}
	EncodeHeader(buf[:HeaderSize], h)
	return buf, nil
}

func DecodePacket(buf []byte) (Header, any, error) {
	h, err := DecodeHeader(buf)
	if err != nil {
		return Header{}, nil, err
	}
	off := HeaderSize
	switch h.Type {
	case MsgJoin:
		t, e := readStr(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		return h, JoinMsg{Ticket: t}, nil
	case MsgJoinAck:
		if off >= len(buf) {
			return Header{}, nil, ErrMalformedFields
		}
		acc := buf[off] == 1
		off++
		pid, e := readStr(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		team, e := readStr(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		reason, e := readStr(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		return h, JoinAckMsg{Accepted: acc, PlayerID: pid, Team: team, Reason: reason}, nil
	case MsgPlayerState:
		pid, e := readStr(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		px, e := readF32(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		py, e := readF32(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		pz, e := readF32(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		yaw, e := readF32(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		pitch, e := readF32(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		if off+3 > len(buf) {
			return Header{}, nil, ErrMalformedFields
		}
		r, g, b := buf[off], buf[off+1], buf[off+2]
		off += 3
		ts, e := readI64(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		return h, PlayerStateMsg{PlayerID: pid, PosX: px, PosY: py, PosZ: pz, Yaw: yaw, Pitch: pitch, ColorR: r, ColorG: g, ColorB: b, ClientTimeMs: ts}, nil
	case MsgShotClaim:
		sh, e := readStr(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		tg, e := readStr(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		if off >= len(buf) {
			return Header{}, nil, ErrMalformedFields
		}
		hz := buf[off]
		off++
		wid, e := readStr(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		ts, e := readI64(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		conf, e := readF32(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		return h, ShotClaimMsg{ShooterID: sh, TargetID: tg, HitZone: hz, WeaponID: wid, ClientTimestampNs: ts, Confidence: conf}, nil
	case MsgDamageEvent:
		sh, e := readStr(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		tg, e := readStr(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		if off >= len(buf) {
			return Header{}, nil, ErrMalformedFields
		}
		hz := buf[off]
		off++
		dmg, e := readU16(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		hp, e := readU16(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		shield, e := readU16(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		if off >= len(buf) {
			return Header{}, nil, ErrMalformedFields
		}
		killed := buf[off] == 1
		return h, DamageEventMsg{ShooterID: sh, TargetID: tg, HitZone: hz, Damage: dmg, RemainingHP: hp, RemainingShield: shield, Killed: killed}, nil
	case MsgRespawn:
		pid, e := readStr(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		sp, e := readU16(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		return h, RespawnMsg{PlayerID: pid, SpawnProtectionMs: sp}, nil
	case MsgMatchState:
		mid, e := readStr(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		if off >= len(buf) {
			return Header{}, nil, ErrMalformedFields
		}
		phase := buf[off]
		off++
		rem, e := readU16(buf, &off)
		if e != nil {
			return Header{}, nil, e
		}
		if off >= len(buf) {
			return Header{}, nil, ErrMalformedFields
		}
		cnt := int(buf[off])
		off++
		if cnt > 32 {
			return Header{}, nil, ErrMalformedFields
		}
		players := make([]PlayerSnapshot, 0, cnt)
		for i := 0; i < cnt; i++ {
			pid, e := readStr(buf, &off)
			if e != nil {
				return Header{}, nil, e
			}
			hp, e := readU16(buf, &off)
			if e != nil {
				return Header{}, nil, e
			}
			sh, e := readU16(buf, &off)
			if e != nil {
				return Header{}, nil, e
			}
			am, e := readU16(buf, &off)
			if e != nil {
				return Header{}, nil, e
			}
			k, e := readU16(buf, &off)
			if e != nil {
				return Header{}, nil, e
			}
			d, e := readU16(buf, &off)
			if e != nil {
				return Header{}, nil, e
			}
			if off >= len(buf) {
				return Header{}, nil, ErrMalformedFields
			}
			alive := buf[off] == 1
			off++
			players = append(players, PlayerSnapshot{PlayerID: pid, HP: hp, Shield: sh, Ammo: am, Kills: k, Deaths: d, Alive: alive})
		}
		return h, MatchStateMsg{MatchID: mid, Phase: phase, RemainingSec: rem, Players: players}, nil
	default:
		return Header{}, nil, ErrUnknownMsgType
	}
}
