using NUnit.Framework;

namespace LightWars.Net.Tests
{
    public sealed class SequencerAndAckTests
    {
        [Test]
        public void SeqGreater_Handles16BitWraparound()
        {
            Assert.IsTrue(PacketSequencer.SeqGreater(1, 65535));
            Assert.IsTrue(PacketSequencer.SeqGreater(0, 65535));
            Assert.IsFalse(PacketSequencer.SeqGreater(65535, 1));
        }

        [Test]
        public void Sequencer_RejectsDuplicatesAndStalePackets()
        {
            var seq = new PacketSequencer();
            Assert.IsTrue(seq.ProcessIncomingSeq(10, out bool dup, out bool stale));
            Assert.IsFalse(dup);
            Assert.IsFalse(stale);

            // Duplicate of latest
            Assert.IsFalse(seq.ProcessIncomingSeq(10, out dup, out stale));
            Assert.IsTrue(dup);

            // Advance to 15, then receive out-of-order 12
            Assert.IsTrue(seq.ProcessIncomingSeq(15, out _, out _));
            Assert.IsTrue(seq.ProcessIncomingSeq(12, out dup, out stale));
            Assert.IsFalse(dup);
            Assert.IsFalse(stale);

            // Duplicate of 12 in ackBits
            Assert.IsFalse(seq.ProcessIncomingSeq(12, out dup, out stale));
            Assert.IsTrue(dup);

            // Stale beyond 32-packet window
            Assert.IsTrue(seq.ProcessIncomingSeq(100, out _, out _));
            Assert.IsFalse(seq.ProcessIncomingSeq(12, out dup, out stale));
            Assert.IsTrue(stale);
        }

        [Test]
        public void AckManager_EnforcesQueueCap64_AndRetransmitsAfterRto()
        {
            var ackMgr = new NetworkAcknowledgementManager();
            byte[] pkt = new byte[32];

            for (ushort i = 1; i <= NetworkAcknowledgementManager.MaxReliableQueue; i++)
            {
                Assert.IsTrue(ackMgr.TrackReliable(i, pkt, pkt.Length, 0.0));
            }
            Assert.IsFalse(ackMgr.TrackReliable(65, pkt, pkt.Length, 0.0));

            int resent = 0;
            Assert.IsTrue(ackMgr.CollectRetransmits(0.200, (_, __) => resent++));
            Assert.AreEqual(NetworkAcknowledgementManager.MaxReliableQueue, resent);

            // Ack packet 1
            ackMgr.ProcessAck(1, 0u, 0.250);
            Assert.AreEqual(NetworkAcknowledgementManager.MaxReliableQueue - 1, ackMgr.PendingCount);
        }
    }
}
