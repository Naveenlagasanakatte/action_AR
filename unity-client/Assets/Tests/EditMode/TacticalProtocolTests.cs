using LightWars.Core;
using NUnit.Framework;

namespace LightWars.Net.Tests
{
    public sealed class TacticalProtocolTests
    {
        [Test]
        public void TacticalUse_And_TacticalEvent_RoundTrip()
        {
            byte[] buf = new byte[NetworkMessageSerializer.MaxDatagram];
            var hdr = new ProtoHeader { SessionId = 123, Seq = 7, Ack = 6, AckBits = 1 };

            int useLen = NetworkMessageSerializer.EncodeTacticalUse(buf, hdr, new ProtoTacticalUse
            {
                TacticalIdx = (byte)TacticalItemType.Rocket,
                AimYaw = 32768
            });
            Assert.AreEqual(NetworkMessageSerializer.HeaderSize + 3, useLen);
            Assert.IsTrue(NetworkMessageSerializer.TryDecodeHeader(buf, useLen, out ProtoHeader decUseHdr, out _));
            Assert.AreEqual(ProtoMsgType.TacticalUse, decUseHdr.Type);
            Assert.IsTrue(NetworkMessageSerializer.TryDecodeTacticalUse(buf, NetworkMessageSerializer.HeaderSize, decUseHdr.PayloadLen, out ProtoTacticalUse decUse));
            Assert.AreEqual((byte)TacticalItemType.Rocket, decUse.TacticalIdx);
            Assert.AreEqual(32768, decUse.AimYaw);

            int evtLen = NetworkMessageSerializer.EncodeTacticalEvent(buf, hdr, new ProtoTacticalEvent
            {
                CasterSlot = 2,
                TacticalIdx = (byte)TacticalItemType.ShieldBoost,
                Result = (byte)TacticalUseResult.Activated,
                CooldownMs = 18000,
                Magnitude = 50,
                AffectedSlot = 2
            });
            Assert.AreEqual(NetworkMessageSerializer.HeaderSize + 8, evtLen);
            Assert.IsTrue(NetworkMessageSerializer.TryDecodeHeader(buf, evtLen, out ProtoHeader decEvtHdr, out _));
            Assert.AreEqual(ProtoMsgType.TacticalEvent, decEvtHdr.Type);
            Assert.IsTrue(NetworkMessageSerializer.TryDecodeTacticalEvent(buf, NetworkMessageSerializer.HeaderSize, decEvtHdr.PayloadLen, out ProtoTacticalEvent decEvt));
            Assert.AreEqual(2, decEvt.CasterSlot);
            Assert.AreEqual(18000, decEvt.CooldownMs);
            Assert.AreEqual(50, decEvt.Magnitude);
        }
    }
}
