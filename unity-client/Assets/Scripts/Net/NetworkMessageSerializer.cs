using System;
using System.Text;
using UnityEngine;

namespace LightWars.Net
{
    public enum ProtoMsgType : byte
    {
        Hello = 1,
        Challenge = 2,
        Join = 3,
        Welcome = 4,
        Reject = 5,
        Ping = 6,
        Pong = 7,
        PlayerState = 8,
        ShotClaim = 9,
        ShotAck = 10,
        DamageEvent = 11,
        Respawn = 12,
        RespawnRequest = 13,
        Reload = 14,
        Equip = 15,
        MatchState = 16,
        Leave = 17,
        Kick = 18,
        TacticalUse = 19,
        TacticalEvent = 20
    }

    public enum ProtoDecodeError : byte
    {
        None = 0,
        TooShort = 1,
        TooLarge = 2,
        BadMagic = 3,
        BadVersion = 4,
        UnknownType = 5,
        MalformedPayload = 6,
        TrailingBytes = 7
    }

    public struct ProtoHeader
    {
        public ushort Magic;
        public byte Version;
        public ProtoMsgType Type;
        public byte Flags;
        public ulong SessionId;
        public ushort Seq;
        public ushort Ack;
        public uint AckBits;
        public ushort PayloadLen;
    }

    public struct ProtoPing { public ulong ClientTimeNs; }
    public struct ProtoPong { public ulong ClientTimeNs; public uint ServerTimeMs; }
    public struct ProtoChallenge { public byte[] Cookie; } // 32 bytes
    public struct ProtoWelcome { public ulong SessionId; public byte PlayerSlot; public byte Team; public uint WeaponTableHash; }
    public struct ProtoReject { public byte Reason; }
    public struct ProtoKick { public byte Reason; }
    public struct ProtoEquip { public byte WeaponIdx; }
    public struct ProtoRespawn { public byte PlayerId; public ushort SpawnProtectionMs; }
    public struct ProtoTacticalUse { public byte TacticalIdx; public ushort AimYaw; }
    public struct ProtoTacticalEvent
    {
        public byte CasterSlot;
        public byte TacticalIdx;
        public byte Result;
        public ushort CooldownMs;
        public ushort Magnitude;
        public byte AffectedSlot;
    }

    public struct ProtoPlayerState
    {
        public short PosX;
        public short PosY;
        public short PosZ;
        public ushort Yaw;
        public ushort Pitch;
        public byte Flags; // bit0=aiming, bit1=reloading
    }

    public struct ProtoShotClaim
    {
        public uint ShotSeq;
        public byte WeaponIdx;
        public byte TargetId;      // 0 = miss / no target
        public byte HitZone;       // 0=None, 1=Body, 2=Head
        public byte ConfidencePct; // 0..100
        public ushort DistanceCm;
        public ulong ClientTimestampNs;
    }

    public struct ProtoShotAck
    {
        public uint ShotSeq;
        public byte Result; // 0=Accepted, 1=Missed, 2=Rejected, 3=Throttled, 4=FriendlyFire
        public ushort RemainingAmmo;
    }

    public struct ProtoDamageEvent
    {
        public byte ShooterId;
        public byte TargetId;
        public byte HitZone;
        public ushort Damage;
        public ushort RemainingHp;
        public ushort RemainingShield;
        public byte Killed;
    }

    public struct ProtoMatchPlayerSnap
    {
        public byte Slot;
        public ushort Hp;
        public ushort Shield;
        public ushort Ammo;
        public ushort Kills;
        public byte Alive;
    }

    public struct ProtoMatchState
    {
        public byte Phase;
        public ushort RemainingSec;
        public byte PlayerCount;
        public ProtoMatchPlayerSnap[] Players; // Preallocated length 8
    }

    /// <summary>
    /// Zero-allocation Little-Endian binary codec matching Phase 8 Go server (/match-server/internal/proto/codec.go).
    /// </summary>
    public static class NetworkMessageSerializer
    {
        public const ushort Magic = 0x4C57;
        public const byte Version = 1;
        public const int HeaderSize = 23;
        public const int MaxDatagram = 1200;
        public const int MinHelloSize = 512;
        public const byte FlagReliable = 1 << 0;

        public static int EncodeHeader(byte[] dst, int offset, in ProtoHeader h)
        {
            WriteU16(dst, offset + 0, Magic);
            dst[offset + 2] = Version;
            dst[offset + 3] = (byte)h.Type;
            dst[offset + 4] = h.Flags;
            WriteU64(dst, offset + 5, h.SessionId);
            WriteU16(dst, offset + 13, h.Seq);
            WriteU16(dst, offset + 15, h.Ack);
            WriteU32(dst, offset + 17, h.AckBits);
            WriteU16(dst, offset + 21, h.PayloadLen);
            return HeaderSize;
        }

        public static bool TryDecodeHeader(byte[] src, int length, out ProtoHeader h, out ProtoDecodeError error)
        {
            h = default;
            if (src == null || length < HeaderSize)
            {
                error = ProtoDecodeError.TooShort;
                return false;
            }
            if (length > MaxDatagram)
            {
                error = ProtoDecodeError.TooLarge;
                return false;
            }

            h.Magic = ReadU16(src, 0);
            h.Version = src[2];
            h.Type = (ProtoMsgType)src[3];
            h.Flags = src[4];
            h.SessionId = ReadU64(src, 5);
            h.Seq = ReadU16(src, 13);
            h.Ack = ReadU16(src, 15);
            h.AckBits = ReadU32(src, 17);
            h.PayloadLen = ReadU16(src, 21);

            if (h.Magic != Magic)
            {
                error = ProtoDecodeError.BadMagic;
                return false;
            }
            if (h.Version != Version)
            {
                error = ProtoDecodeError.BadVersion;
                return false;
            }
            if (HeaderSize + h.PayloadLen != length)
            {
                error = ProtoDecodeError.TrailingBytes;
                return false;
            }
            if ((byte)h.Type < (byte)ProtoMsgType.Hello || (byte)h.Type > (byte)ProtoMsgType.TacticalEvent)
            {
                error = ProtoDecodeError.UnknownType;
                return false;
            }

            error = ProtoDecodeError.None;
            return true;
        }

        public static int EncodeHello(byte[] dst, ProtoHeader h)
        {
            const int payloadLen = MinHelloSize - HeaderSize; // 489 bytes -> 512 total
            h.Type = ProtoMsgType.Hello;
            h.Flags = 0;
            h.SessionId = 0;
            h.PayloadLen = payloadLen;
            EncodeHeader(dst, 0, h);
            Array.Clear(dst, HeaderSize, payloadLen);
            return MinHelloSize;
        }

        public static int EncodeJoin(byte[] dst, ProtoHeader h, byte[] cookie32, string ticket)
        {
            if (cookie32 == null || cookie32.Length != 32)
                throw new ArgumentException("Cookie must be 32 bytes.", nameof(cookie32));
            if (string.IsNullOrEmpty(ticket))
                throw new ArgumentException("Ticket must not be empty.", nameof(ticket));

            int ticketBytes = Encoding.UTF8.GetByteCount(ticket);
            int payloadLen = 32 + 2 + ticketBytes;
            if (HeaderSize + payloadLen > MaxDatagram)
                throw new ArgumentException("Join datagram exceeds MaxDatagram.");

            h.Type = ProtoMsgType.Join;
            h.Flags |= FlagReliable;
            h.PayloadLen = (ushort)payloadLen;
            EncodeHeader(dst, 0, h);
            Buffer.BlockCopy(cookie32, 0, dst, HeaderSize, 32);
            WriteU16(dst, HeaderSize + 32, (ushort)ticketBytes);
            Encoding.UTF8.GetBytes(ticket, 0, ticket.Length, dst, HeaderSize + 34);
            return HeaderSize + payloadLen;
        }

        public static bool TryDecodeJoin(byte[] src, int payloadOffset, int payloadLen, byte[] cookieOut32, out string ticket)
        {
            ticket = null;
            if (src == null || cookieOut32 == null || cookieOut32.Length < 32) return false;
            if (payloadLen < 34) return false;
            if (HeaderSize + payloadLen > MaxDatagram) return false;
            if (payloadOffset < 0 || payloadOffset + payloadLen > src.Length) return false;

            ushort ticketBytes = ReadU16(src, payloadOffset + 32);
            if (ticketBytes == 0 || 34 + ticketBytes != payloadLen) return false;

            Buffer.BlockCopy(src, payloadOffset, cookieOut32, 0, 32);
            ticket = Encoding.UTF8.GetString(src, payloadOffset + 34, ticketBytes);
            return true;
        }

        public static int EncodePing(byte[] dst, ProtoHeader h, in ProtoPing m)
        {
            h.Type = ProtoMsgType.Ping;
            h.PayloadLen = 8;
            EncodeHeader(dst, 0, h);
            WriteU64(dst, HeaderSize, m.ClientTimeNs);
            return HeaderSize + 8;
        }

        public static bool TryDecodePing(byte[] src, int payloadOffset, int payloadLen, out ProtoPing m)
        {
            m = default;
            if (payloadLen != 8) return false;
            m.ClientTimeNs = ReadU64(src, payloadOffset);
            return true;
        }

        public static int EncodePong(byte[] dst, ProtoHeader h, in ProtoPong m)
        {
            h.Type = ProtoMsgType.Pong;
            h.PayloadLen = 12;
            EncodeHeader(dst, 0, h);
            WriteU64(dst, HeaderSize, m.ClientTimeNs);
            WriteU32(dst, HeaderSize + 8, m.ServerTimeMs);
            return HeaderSize + 12;
        }

        public static bool TryDecodePong(byte[] src, int payloadOffset, int payloadLen, out ProtoPong m)
        {
            m = default;
            if (payloadLen != 12) return false;
            m.ClientTimeNs = ReadU64(src, payloadOffset);
            m.ServerTimeMs = ReadU32(src, payloadOffset + 8);
            return true;
        }

        public static bool TryDecodeChallenge(byte[] src, int payloadOffset, int payloadLen, byte[] cookieOut32)
        {
            if (payloadLen != 32 || cookieOut32 == null || cookieOut32.Length < 32) return false;
            Buffer.BlockCopy(src, payloadOffset, cookieOut32, 0, 32);
            return true;
        }

        public static bool TryDecodeWelcome(byte[] src, int payloadOffset, int payloadLen, out ProtoWelcome w)
        {
            w = default;
            if (payloadLen != 14) return false;
            w.SessionId = ReadU64(src, payloadOffset);
            w.PlayerSlot = src[payloadOffset + 8];
            w.Team = src[payloadOffset + 9];
            w.WeaponTableHash = ReadU32(src, payloadOffset + 10);
            return true;
        }

        public static bool TryDecodeReject(byte[] src, int payloadOffset, int payloadLen, out ProtoReject r)
        {
            r = default;
            if (payloadLen != 1) return false;
            r.Reason = src[payloadOffset];
            return true;
        }

        public static bool TryDecodeKick(byte[] src, int payloadOffset, int payloadLen, out ProtoKick k)
        {
            k = default;
            if (payloadLen != 1) return false;
            k.Reason = src[payloadOffset];
            return true;
        }

        public static int EncodePlayerState(byte[] dst, ProtoHeader h, in ProtoPlayerState m)
        {
            h.Type = ProtoMsgType.PlayerState;
            h.PayloadLen = 11;
            EncodeHeader(dst, 0, h);
            WriteU16(dst, HeaderSize + 0, (ushort)m.PosX);
            WriteU16(dst, HeaderSize + 2, (ushort)m.PosY);
            WriteU16(dst, HeaderSize + 4, (ushort)m.PosZ);
            WriteU16(dst, HeaderSize + 6, m.Yaw);
            WriteU16(dst, HeaderSize + 8, m.Pitch);
            dst[HeaderSize + 10] = m.Flags;
            return HeaderSize + 11;
        }

        public static bool TryDecodePlayerState(byte[] src, int payloadOffset, int payloadLen, out ProtoPlayerState m)
        {
            m = default;
            if (payloadLen != 11) return false;
            m.PosX = (short)ReadU16(src, payloadOffset + 0);
            m.PosY = (short)ReadU16(src, payloadOffset + 2);
            m.PosZ = (short)ReadU16(src, payloadOffset + 4);
            m.Yaw = ReadU16(src, payloadOffset + 6);
            m.Pitch = ReadU16(src, payloadOffset + 8);
            m.Flags = src[payloadOffset + 10];
            return true;
        }

        public static int EncodeShotClaim(byte[] dst, ProtoHeader h, in ProtoShotClaim m)
        {
            h.Type = ProtoMsgType.ShotClaim;
            h.Flags |= FlagReliable;
            h.PayloadLen = 18;
            EncodeHeader(dst, 0, h);
            WriteU32(dst, HeaderSize + 0, m.ShotSeq);
            dst[HeaderSize + 4] = m.WeaponIdx;
            dst[HeaderSize + 5] = m.TargetId;
            dst[HeaderSize + 6] = m.HitZone;
            dst[HeaderSize + 7] = m.ConfidencePct;
            WriteU16(dst, HeaderSize + 8, m.DistanceCm);
            WriteU64(dst, HeaderSize + 10, m.ClientTimestampNs);
            return HeaderSize + 18;
        }

        public static bool TryDecodeShotClaim(byte[] src, int payloadOffset, int payloadLen, out ProtoShotClaim m)
        {
            m = default;
            if (payloadLen != 18) return false;
            m.ShotSeq = ReadU32(src, payloadOffset + 0);
            m.WeaponIdx = src[payloadOffset + 4];
            m.TargetId = src[payloadOffset + 5];
            m.HitZone = src[payloadOffset + 6];
            m.ConfidencePct = src[payloadOffset + 7];
            m.DistanceCm = ReadU16(src, payloadOffset + 8);
            m.ClientTimestampNs = ReadU64(src, payloadOffset + 10);
            return true;
        }

        public static bool TryDecodeShotAck(byte[] src, int payloadOffset, int payloadLen, out ProtoShotAck m)
        {
            m = default;
            if (payloadLen != 7) return false;
            m.ShotSeq = ReadU32(src, payloadOffset + 0);
            m.Result = src[payloadOffset + 4];
            m.RemainingAmmo = ReadU16(src, payloadOffset + 5);
            return true;
        }

        public static bool TryDecodeDamageEvent(byte[] src, int payloadOffset, int payloadLen, out ProtoDamageEvent m)
        {
            m = default;
            if (payloadLen != 10) return false;
            m.ShooterId = src[payloadOffset + 0];
            m.TargetId = src[payloadOffset + 1];
            m.HitZone = src[payloadOffset + 2];
            m.Damage = ReadU16(src, payloadOffset + 3);
            m.RemainingHp = ReadU16(src, payloadOffset + 5);
            m.RemainingShield = ReadU16(src, payloadOffset + 7);
            m.Killed = src[payloadOffset + 9];
            return true;
        }

        public static bool TryDecodeRespawn(byte[] src, int payloadOffset, int payloadLen, out ProtoRespawn m)
        {
            m = default;
            if (payloadLen != 3) return false;
            m.PlayerId = src[payloadOffset + 0];
            m.SpawnProtectionMs = ReadU16(src, payloadOffset + 1);
            return true;
        }

        public static int EncodeEquip(byte[] dst, ProtoHeader h, byte weaponIdx)
        {
            h.Type = ProtoMsgType.Equip;
            h.Flags |= FlagReliable;
            h.PayloadLen = 1;
            EncodeHeader(dst, 0, h);
            dst[HeaderSize] = weaponIdx;
            return HeaderSize + 1;
        }

        public static int EncodeEmptyReliable(byte[] dst, ProtoHeader h, ProtoMsgType type)
        {
            h.Type = type;
            h.Flags |= FlagReliable;
            h.PayloadLen = 0;
            EncodeHeader(dst, 0, h);
            return HeaderSize;
        }

        public static bool TryDecodeMatchState(byte[] src, int payloadOffset, int payloadLen, ref ProtoMatchState m)
        {
            if (payloadLen < 4) return false;
            byte cnt = src[payloadOffset + 3];
            if (cnt > 8) return false;
            if (payloadLen != 4 + cnt * 10) return false;
            if (m.Players == null || m.Players.Length < 8)
            {
                m.Players = new ProtoMatchPlayerSnap[8];
            }

            m.Phase = src[payloadOffset + 0];
            m.RemainingSec = ReadU16(src, payloadOffset + 1);
            m.PlayerCount = cnt;

            int pos = payloadOffset + 4;
            for (int i = 0; i < cnt; i++)
            {
                m.Players[i] = new ProtoMatchPlayerSnap
                {
                    Slot = src[pos + 0],
                    Hp = ReadU16(src, pos + 1),
                    Shield = ReadU16(src, pos + 3),
                    Ammo = ReadU16(src, pos + 5),
                    Kills = ReadU16(src, pos + 7),
                    Alive = src[pos + 9]
                };
                pos += 10;
            }
            return true;
        }

        public static int EncodeTacticalUse(byte[] dst, ProtoHeader h, in ProtoTacticalUse m)
        {
            h.Type = ProtoMsgType.TacticalUse;
            h.Flags |= FlagReliable;
            h.PayloadLen = 3;
            EncodeHeader(dst, 0, h);
            dst[HeaderSize + 0] = m.TacticalIdx;
            WriteU16(dst, HeaderSize + 1, m.AimYaw);
            return HeaderSize + 3;
        }

        public static bool TryDecodeTacticalUse(byte[] src, int payloadOffset, int payloadLen, out ProtoTacticalUse m)
        {
            m = default;
            if (payloadLen != 3) return false;
            m.TacticalIdx = src[payloadOffset + 0];
            m.AimYaw = ReadU16(src, payloadOffset + 1);
            return true;
        }

        public static int EncodeTacticalEvent(byte[] dst, ProtoHeader h, in ProtoTacticalEvent m)
        {
            h.Type = ProtoMsgType.TacticalEvent;
            h.Flags |= FlagReliable;
            h.PayloadLen = 8;
            EncodeHeader(dst, 0, h);
            dst[HeaderSize + 0] = m.CasterSlot;
            dst[HeaderSize + 1] = m.TacticalIdx;
            dst[HeaderSize + 2] = m.Result;
            WriteU16(dst, HeaderSize + 3, m.CooldownMs);
            WriteU16(dst, HeaderSize + 5, m.Magnitude);
            dst[HeaderSize + 7] = m.AffectedSlot;
            return HeaderSize + 8;
        }

        public static bool TryDecodeTacticalEvent(byte[] src, int payloadOffset, int payloadLen, out ProtoTacticalEvent m)
        {
            m = default;
            if (payloadLen != 8) return false;
            m.CasterSlot = src[payloadOffset + 0];
            m.TacticalIdx = src[payloadOffset + 1];
            m.Result = src[payloadOffset + 2];
            m.CooldownMs = ReadU16(src, payloadOffset + 3);
            m.Magnitude = ReadU16(src, payloadOffset + 5);
            m.AffectedSlot = src[payloadOffset + 7];
            return true;
        }

        public static short QuantizeCm(float meters)
        {
            int cm = Mathf.RoundToInt(meters * 100f);
            if (cm > 32767) cm = 32767;
            if (cm < -32767) cm = -32767;
            return (short)cm;
        }

        public static Vector3 DequantizeCm(short x, short y, short z)
        {
            return new Vector3(x * 0.01f, y * 0.01f, z * 0.01f);
        }

        public static ushort QuantizeAngleDeg(float degrees)
        {
            float norm = Mathf.Repeat(degrees, 360f) / 360f;
            return (ushort)Mathf.RoundToInt(norm * 65535f);
        }

        public static float DequantizeAngleDeg(ushort q)
        {
            return (q / 65535f) * 360f;
        }

        private static void WriteU16(byte[] b, int o, ushort v)
        {
            b[o] = (byte)(v & 0xFF);
            b[o + 1] = (byte)((v >> 8) & 0xFF);
        }

        private static void WriteU32(byte[] b, int o, uint v)
        {
            b[o] = (byte)(v & 0xFF);
            b[o + 1] = (byte)((v >> 8) & 0xFF);
            b[o + 2] = (byte)((v >> 16) & 0xFF);
            b[o + 3] = (byte)((v >> 24) & 0xFF);
        }

        private static void WriteU64(byte[] b, int o, ulong v)
        {
            for (int i = 0; i < 8; i++)
            {
                b[o + i] = (byte)((v >> (8 * i)) & 0xFF);
            }
        }

        private static ushort ReadU16(byte[] b, int o) => (ushort)(b[o] | (b[o + 1] << 8));

        private static uint ReadU32(byte[] b, int o) =>
            (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));

        private static ulong ReadU64(byte[] b, int o)
        {
            ulong v = 0;
            for (int i = 0; i < 8; i++)
            {
                v |= ((ulong)b[o + i]) << (8 * i);
            }
            return v;
        }
    }
}
