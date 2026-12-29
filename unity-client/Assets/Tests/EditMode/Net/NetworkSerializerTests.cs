using System;
using NUnit.Framework;

namespace LightWars.Net.Tests
{
    public sealed class NetworkSerializerTests
    {
        [Test]
        public void Ping_MatchesGoldenVectorFromPhase8()
        {
            const string expectedHex = "574c0106000000000000000000010000000000000008008096980000000000";
            byte[] buf = new byte[NetworkMessageSerializer.MaxDatagram];
            var hdr = new ProtoHeader
            {
                Magic = NetworkMessageSerializer.Magic,
                Version = NetworkMessageSerializer.Version,
                Type = ProtoMsgType.Ping,
                Flags = 0,
                SessionId = 0,
                Seq = 1,
                Ack = 0,
                AckBits = 0
            };

            int len = NetworkMessageSerializer.EncodePing(buf, hdr, new ProtoPing { ClientTimeNs = 10_000_000UL });
            Assert.AreEqual(31, len);
            Assert.AreEqual(expectedHex, ToHex(buf, len));
        }

        [Test]
        public void ShotClaim_RoundTrip_MatchesGoCodecLayout()
        {
            byte[] buf = new byte[NetworkMessageSerializer.MaxDatagram];
            var hdr = new ProtoHeader
            {
                SessionId = 42,
                Seq = 5,
                Ack = 4,
                AckBits = 3
            };
            var claim = new ProtoShotClaim
            {
                ShotSeq = 10,
                WeaponIdx = 1,
                TargetId = 2,
                HitZone = 2,
                ConfidencePct = 90,
                DistanceCm = 356,
                ClientTimestampNs = 10_000_000UL
            };

            int len = NetworkMessageSerializer.EncodeShotClaim(buf, hdr, claim);
            Assert.AreEqual(NetworkMessageSerializer.HeaderSize + 18, len);

            Assert.IsTrue(NetworkMessageSerializer.TryDecodeHeader(buf, len, out ProtoHeader decHdr, out ProtoDecodeError err));
            Assert.AreEqual(ProtoDecodeError.None, err);
            Assert.AreEqual(ProtoMsgType.ShotClaim, decHdr.Type);
            Assert.AreEqual(NetworkMessageSerializer.FlagReliable, decHdr.Flags & NetworkMessageSerializer.FlagReliable);
            Assert.AreEqual(42UL, decHdr.SessionId);

            Assert.IsTrue(NetworkMessageSerializer.TryDecodeShotClaim(buf, NetworkMessageSerializer.HeaderSize, decHdr.PayloadLen, out ProtoShotClaim dec));
            Assert.AreEqual(10u, dec.ShotSeq);
            Assert.AreEqual(1, dec.WeaponIdx);
            Assert.AreEqual(2, dec.TargetId);
            Assert.AreEqual(2, dec.HitZone);
            Assert.AreEqual(90, dec.ConfidencePct);
            Assert.AreEqual(356, dec.DistanceCm);
            Assert.AreEqual(10_000_000UL, dec.ClientTimestampNs);
        }

        [Test]
        public void ShotClaim_MatchesGoldenVector()
        {
            const string expectedHex = "574c0109010100000000000000050004000300000012000a0000000002025a64018096980000000000";
            byte[] buf = new byte[NetworkMessageSerializer.MaxDatagram];
            var hdr = new ProtoHeader
            {
                SessionId = 1,
                Seq = 5,
                Ack = 4,
                AckBits = 3
            };
            var claim = new ProtoShotClaim
            {
                ShotSeq = 10,
                WeaponIdx = 0,
                TargetId = 2,
                HitZone = 2,
                ConfidencePct = 90,
                DistanceCm = 356,
                ClientTimestampNs = 10_000_000UL
            };

            int len = NetworkMessageSerializer.EncodeShotClaim(buf, hdr, claim);
            Assert.AreEqual(41, len);
            Assert.AreEqual(expectedHex, ToHex(buf, len));
        }

        [Test]
        public void Join_MatchesGoldenVector_AndRoundTrips()
        {
            const string expectedHex = "574c010301000000000000000002000100000000002d00000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f0b00746573742d7469636b6574";
            byte[] cookie = new byte[32];
            for (int i = 0; i < 32; i++) cookie[i] = (byte)i;
            byte[] buf = new byte[NetworkMessageSerializer.MaxDatagram];
            var hdr = new ProtoHeader
            {
                SessionId = 0,
                Seq = 2,
                Ack = 1,
                AckBits = 0
            };

            int len = NetworkMessageSerializer.EncodeJoin(buf, hdr, cookie, "test-ticket");
            Assert.AreEqual(68, len);
            Assert.AreEqual(expectedHex, ToHex(buf, len));

            Assert.IsTrue(NetworkMessageSerializer.TryDecodeHeader(buf, len, out ProtoHeader decHdr, out ProtoDecodeError err));
            Assert.AreEqual(ProtoDecodeError.None, err);
            Assert.AreEqual(ProtoMsgType.Join, decHdr.Type);
            Assert.AreEqual(NetworkMessageSerializer.FlagReliable, decHdr.Flags & NetworkMessageSerializer.FlagReliable);

            byte[] outCookie = new byte[32];
            Assert.IsTrue(NetworkMessageSerializer.TryDecodeJoin(buf, NetworkMessageSerializer.HeaderSize, decHdr.PayloadLen, outCookie, out string ticket));
            CollectionAssert.AreEqual(cookie, outCookie);
            Assert.AreEqual("test-ticket", ticket);
        }

        [Test]
        public void Join_InvalidPayloadsRejected()
        {
            byte[] cookie = new byte[32];
            byte[] buf = new byte[NetworkMessageSerializer.MaxDatagram];
            Assert.Throws<ArgumentException>(() => NetworkMessageSerializer.EncodeJoin(buf, new ProtoHeader(), cookie, ""));
            Assert.Throws<ArgumentException>(() => NetworkMessageSerializer.EncodeJoin(buf, new ProtoHeader(), cookie, new string('x', NetworkMessageSerializer.MaxDatagram)));

            Assert.IsFalse(NetworkMessageSerializer.TryDecodeJoin(buf, 0, 33, cookie, out _));
            Array.Clear(buf, 0, 34);
            Assert.IsFalse(NetworkMessageSerializer.TryDecodeJoin(buf, 0, 34, cookie, out _)); // ticketLen == 0
            buf[32] = 5; // ticketLen = 5, but payloadLen only has 1 byte after length
            Assert.IsFalse(NetworkMessageSerializer.TryDecodeJoin(buf, 0, 35, cookie, out _));
        }

        [Test]
        public void Hello_IsPaddedToAtLeast512Bytes()
        {
            byte[] buf = new byte[NetworkMessageSerializer.MaxDatagram];
            int len = NetworkMessageSerializer.EncodeHello(buf, new ProtoHeader { Seq = 1 });
            Assert.GreaterOrEqual(len, 512);
            Assert.IsTrue(NetworkMessageSerializer.TryDecodeHeader(buf, len, out ProtoHeader h, out _));
            Assert.AreEqual(ProtoMsgType.Hello, h.Type);
        }

        [Test]
        public void InvalidPackets_AreRejectedWithoutThrowing()
        {
            byte[] shortBuf = new byte[10];
            Assert.IsFalse(NetworkMessageSerializer.TryDecodeHeader(shortBuf, 10, out _, out ProtoDecodeError err));
            Assert.AreEqual(ProtoDecodeError.TooShort, err);

            byte[] badMagic = new byte[NetworkMessageSerializer.HeaderSize];
            Assert.IsFalse(NetworkMessageSerializer.TryDecodeHeader(badMagic, badMagic.Length, out _, out err));
            Assert.AreEqual(ProtoDecodeError.BadMagic, err);

            byte[] badVer = new byte[NetworkMessageSerializer.HeaderSize];
            badVer[0] = 0x57;
            badVer[1] = 0x4C;
            badVer[2] = 99;
            badVer[3] = (byte)ProtoMsgType.Ping;
            Assert.IsFalse(NetworkMessageSerializer.TryDecodeHeader(badVer, badVer.Length, out _, out err));
            Assert.AreEqual(ProtoDecodeError.BadVersion, err);
        }

        private static string ToHex(byte[] data, int len)
        {
            char[] c = new char[len * 2];
            const string hex = "0123456789abcdef";
            for (int i = 0; i < len; i++)
            {
                c[i * 2] = hex[(data[i] >> 4) & 0xF];
                c[i * 2 + 1] = hex[data[i] & 0xF];
            }
            return new string(c);
        }
    }
}
