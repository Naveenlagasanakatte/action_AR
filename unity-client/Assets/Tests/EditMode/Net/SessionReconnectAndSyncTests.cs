using System;
using System.Collections.Generic;
using LightWars.Core;
using NUnit.Framework;
using UnityEngine;

namespace LightWars.Net.Tests
{
    public sealed class SessionReconnectAndSyncTests
    {
        private sealed class FakeTimeSource : ITimeSource
        {
            public double NowSeconds { get; set; }
        }

        private sealed class FakeNetworkTransport : INetworkTransport
        {
            public readonly Queue<byte[]> Outgoing = new Queue<byte[]>();
            public readonly Queue<byte[]> Incoming = new Queue<byte[]>();
            public bool DropNextSend { get; set; }
            public bool IsOpen { get; private set; }
            public int LocalPort => 50000;

            public bool Open(string remoteHost, int remotePort) { IsOpen = true; return true; }
            public void Close() { IsOpen = false; }
            public void Dispose() { Close(); }

            public bool Send(byte[] buffer, int length)
            {
                if (!IsOpen) return false;
                if (DropNextSend) { DropNextSend = false; return true; } // Simulated network packet loss
                byte[] copy = new byte[length];
                Buffer.BlockCopy(buffer, 0, copy, 0, length);
                Outgoing.Enqueue(copy);
                return true;
            }

            public bool TryReceive(byte[] buffer, out int length)
            {
                if (Incoming.Count == 0) { length = 0; return false; }
                byte[] pkt = Incoming.Dequeue();
                length = pkt.Length;
                Buffer.BlockCopy(pkt, 0, buffer, 0, length);
                return true;
            }

            public void PushServerPacket(byte[] pkt) => Incoming.Enqueue(pkt);
        }

        [Test]
        public void Handshake_Timeout_And_Reconnect_Lifecycle()
        {
            var bus = new EventBus();
            var time = new FakeTimeSource { NowSeconds = 1.0 };
            var transport = new FakeNetworkTransport();
            var session = new NetworkSessionManager();
            var dispatcher = new NetworkEventDispatcher(bus);
            var sync = new NetworkStateSynchronizer(session, dispatcher);
            var conn = new NetworkConnectionManager(transport, time, session, sync, dispatcher);

            Assert.IsTrue(conn.Connect("127.0.0.1", 7777, "match-1", "jwt-ticket", MultiplayerGameMode.FreeForAll));
            Assert.AreEqual(NetworkConnectionState.Handshaking, conn.State);
            Assert.AreEqual(1, transport.Outgoing.Count); // Hello

            // Server sends Challenge
            byte[] challengePkt = new byte[NetworkMessageSerializer.HeaderSize + 32];
            NetworkMessageSerializer.EncodeHeader(challengePkt, 0, new ProtoHeader
            {
                Type = ProtoMsgType.Challenge,
                Seq = 1,
                PayloadLen = 32
            });
            transport.PushServerPacket(challengePkt);

            conn.Tick(0.016f);
            Assert.AreEqual(2, transport.Outgoing.Count); // Hello + Join

            // Server sends Welcome (sessionId=99, slot=1, team=0)
            byte[] welcomePkt = new byte[NetworkMessageSerializer.HeaderSize + 14];
            NetworkMessageSerializer.EncodeHeader(welcomePkt, 0, new ProtoHeader
            {
                Type = ProtoMsgType.Welcome,
                Seq = 2,
                Ack = 2,
                PayloadLen = 14
            });
            welcomePkt[NetworkMessageSerializer.HeaderSize] = 99; // sessionId = 99 LE
            welcomePkt[NetworkMessageSerializer.HeaderSize + 8] = 1; // slot = 1
            welcomePkt[NetworkMessageSerializer.HeaderSize + 9] = 0; // team = 0
            transport.PushServerPacket(welcomePkt);

            conn.Tick(0.016f);
            Assert.AreEqual(NetworkConnectionState.Connected, conn.State);
            Assert.AreEqual(99UL, session.SessionId);
            Assert.AreEqual(1, session.LocalPlayerSlot);

            // Simulate idle timeout (>5s without packets) -> triggers Reconnecting
            time.NowSeconds = 7.0;
            conn.Tick(0.016f);
            Assert.AreEqual(NetworkConnectionState.Reconnecting, conn.State);
            Assert.AreEqual(DisconnectReason.Timeout, conn.LastDisconnectReason);
        }

        [Test]
        public void MultiplayerShotSink_SubmitsShotClaimOnEveryTriggerPull_IncludingMiss()
        {
            var bus = new EventBus();
            var time = new FakeTimeSource { NowSeconds = 10.0 };
            var transport = new FakeNetworkTransport();
            var session = new NetworkSessionManager();
            var dispatcher = new NetworkEventDispatcher(bus);
            var sync = new NetworkStateSynchronizer(session, dispatcher);
            var conn = new NetworkConnectionManager(transport, time, session, sync, dispatcher);

            // Put into Connected state via Welcome
            conn.Connect("127.0.0.1", 7777, "m1", "t1", MultiplayerGameMode.Teams);
            byte[] welcomePkt = new byte[NetworkMessageSerializer.HeaderSize + 14];
            NetworkMessageSerializer.EncodeHeader(welcomePkt, 0, new ProtoHeader { Type = ProtoMsgType.Welcome, Seq = 1, PayloadLen = 14 });
            welcomePkt[NetworkMessageSerializer.HeaderSize] = 77;
            welcomePkt[NetworkMessageSerializer.HeaderSize + 8] = 1;
            transport.PushServerPacket(welcomePkt);
            conn.Tick(0.016f);
            transport.Outgoing.Clear();

            var sink = new MultiplayerShotSink(conn, null, new DefaultUnknownTargetAttributor(), bus);
            sink.SubmitShot(new ShotFiredEvent("pistol", Pose.identity, new Ray(Vector3.zero, Vector3.forward), 1, 10.0));

            Assert.AreEqual(1, transport.Outgoing.Count);
            byte[] sent = transport.Outgoing.Dequeue();
            Assert.IsTrue(NetworkMessageSerializer.TryDecodeHeader(sent, sent.Length, out ProtoHeader h, out _));
            Assert.AreEqual(ProtoMsgType.ShotClaim, h.Type);
            Assert.IsTrue(NetworkMessageSerializer.TryDecodeShotClaim(sent, NetworkMessageSerializer.HeaderSize, h.PayloadLen, out ProtoShotClaim claim));
            Assert.AreEqual(0, claim.TargetId); // Miss / unattributed
            Assert.AreEqual(1u, claim.ShotSeq);
        }
    }
}
