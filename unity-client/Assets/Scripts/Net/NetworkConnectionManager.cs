using System;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Net
{
    /// <summary>
    /// Pure C# UDP connection, handshake (Hello -> Challenge -> Join -> Welcome),
    /// reliability pump, timeout, and reconnect coordinator.
    /// </summary>
    public sealed class NetworkConnectionManager
    {
        private readonly INetworkTransport _transport;
        private readonly ITimeSource _time;
        private readonly PacketSequencer _sequencer = new PacketSequencer();
        private readonly NetworkAcknowledgementManager _ackMgr = new NetworkAcknowledgementManager();
        private readonly NetworkTimeoutHandler _timeouts = new NetworkTimeoutHandler();
        private readonly NetworkReconnectionManager _reconnect = new NetworkReconnectionManager();
        private readonly NetworkSessionManager _session;
        private readonly NetworkStateSynchronizer _sync;
        private readonly NetworkEventDispatcher _dispatcher;

        private readonly byte[] _sendBuffer = new byte[NetworkMessageSerializer.MaxDatagram];
        private readonly byte[] _recvBuffer = new byte[NetworkMessageSerializer.MaxDatagram];
        private readonly byte[] _cookieBuffer = new byte[32];
        private ProtoMatchState _scratchMatchState = new ProtoMatchState
        {
            Players = new ProtoMatchPlayerSnap[8]
        };

        private string _remoteHost;
        private int _remotePort;
        private bool _helloSent;
        private bool _joinSent;
        private ulong _lastPingClientNs;

        public NetworkConnectionState State { get; private set; } = NetworkConnectionState.Disconnected;
        public DisconnectReason LastDisconnectReason { get; private set; } = DisconnectReason.None;
        public int RttMs => (int)Math.Round(_timeouts.SmoothedRttMs);
        public long InvalidPacketCount { get; private set; }
        public long DuplicatePacketCount { get; private set; }
        public long PacketsSentCount { get; private set; }
        public long PacketsReceivedCount { get; private set; }
        public NetworkTimeoutHandler Timeouts => _timeouts;

        public NetworkConnectionManager(
            INetworkTransport transport,
            ITimeSource time,
            NetworkSessionManager session,
            NetworkStateSynchronizer sync,
            NetworkEventDispatcher dispatcher)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _time = time ?? throw new ArgumentNullException(nameof(time));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _sync = sync ?? throw new ArgumentNullException(nameof(sync));
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        }

        public bool Connect(string host, int port, string matchId, string ticket, MultiplayerGameMode mode)
        {
            _remoteHost = host;
            _remotePort = port;
            _session.BeginSessionAttempt(matchId, ticket, mode);
            _reconnect.Reset();
            return StartHandshake();
        }

        public void Disconnect(DisconnectReason reason = DisconnectReason.UserLeft)
        {
            if (State == NetworkConnectionState.Connected && _session.IsSessionActive)
            {
                SendReliableEmpty(ProtoMsgType.Leave);
            }
            _transport.Close();
            _session.Invalidate();
            _sequencer.Reset();
            _ackMgr.Reset();
            _reconnect.Reset();
            SetState(NetworkConnectionState.Disconnected, reason);
        }

        public void OnAppBackgrounded()
        {
            if (State == NetworkConnectionState.Connected || State == NetworkConnectionState.Handshaking)
            {
                _transport.Close();
                _session.Invalidate();
                SetState(NetworkConnectionState.Reconnecting, DisconnectReason.Timeout);
            }
        }

        public void OnAppForegrounded()
        {
            if (State == NetworkConnectionState.Reconnecting && !string.IsNullOrEmpty(_session.Ticket))
            {
                StartHandshake();
            }
        }

        public void Tick(float deltaTime)
        {
            double now = _time.NowSeconds;

            if (State == NetworkConnectionState.Reconnecting)
            {
                if (_reconnect.ShouldAttemptNow(now))
                {
                    if (!StartHandshake())
                    {
                        HandleDisconnect(DisconnectReason.TransportError, allowReconnect: true);
                    }
                }
                return;
            }

            if (State != NetworkConnectionState.Handshaking && State != NetworkConnectionState.Connected)
            {
                return;
            }

            PumpIncoming(now);

            if (State == NetworkConnectionState.Handshaking)
            {
                if (_timeouts.IsHandshakeTimedOut(now))
                {
                    HandleDisconnect(DisconnectReason.Timeout, allowReconnect: true);
                }
                else if (!_helloSent || (!_joinSent && _timeouts.ShouldSendPing(now)))
                {
                    SendHello();
                }
                else if (_joinSent)
                {
                    bool ok = _ackMgr.CollectRetransmits(now, (buf, len) =>
                    {
                        if (_transport.Send(buf, len))
                        {
                            PacketsSentCount++;
                        }
                    });
                    if (!ok)
                    {
                        HandleDisconnect(DisconnectReason.Timeout, allowReconnect: true);
                    }
                }
                return;
            }

            // Connected state
            if (_timeouts.IsConnectionTimedOut(now))
            {
                HandleDisconnect(DisconnectReason.Timeout, allowReconnect: true);
                return;
            }

            if (_timeouts.ShouldSendPing(now))
            {
                SendPing(now);
            }

            using (PerfMarkers.NetSend.Auto())
            {
                bool ok = _ackMgr.CollectRetransmits(now, (buf, len) =>
                {
                    if (_transport.Send(buf, len))
                    {
                        PacketsSentCount++;
                    }
                });
                if (!ok)
                {
                    HandleDisconnect(DisconnectReason.Timeout, allowReconnect: true);
                    return;
                }
            }

            _sync.TickInterpolation(deltaTime);
        }

        public bool SendPlayerState(in ProtoPlayerState state)
        {
            if (State != NetworkConnectionState.Connected || !_session.IsSessionActive) return false;
            using (PerfMarkers.NetSend.Auto())
            {
                ProtoHeader h = BuildHeader(reliable: false);
                int len = NetworkMessageSerializer.EncodePlayerState(_sendBuffer, h, state);
                if (_transport.Send(_sendBuffer, len))
                {
                    PacketsSentCount++;
                    return true;
                }
                return false;
            }
        }

        public bool SendShotClaim(in ProtoShotClaim claim)
        {
            if (State != NetworkConnectionState.Connected || !_session.IsSessionActive) return false;
            using (PerfMarkers.NetSend.Auto())
            {
                ProtoHeader h = BuildHeader(reliable: true);
                int len = NetworkMessageSerializer.EncodeShotClaim(_sendBuffer, h, claim);
                return SendReliableBuffer(h.Seq, len);
            }
        }

        public bool SendEquip(byte weaponIdx)
        {
            if (State != NetworkConnectionState.Connected || !_session.IsSessionActive) return false;
            ProtoHeader h = BuildHeader(reliable: true);
            int len = NetworkMessageSerializer.EncodeEquip(_sendBuffer, h, weaponIdx);
            return SendReliableBuffer(h.Seq, len);
        }

        public bool SendReload()
        {
            return SendReliableEmpty(ProtoMsgType.Reload);
        }

        public bool SendRespawnRequest()
        {
            return SendReliableEmpty(ProtoMsgType.RespawnRequest);
        }

        public bool SendTacticalUse(byte tacticalIdx, ushort aimYaw)
        {
            if (State != NetworkConnectionState.Connected || !_session.IsSessionActive) return false;
            using (PerfMarkers.NetSend.Auto())
            {
                ProtoHeader h = BuildHeader(reliable: true);
                int len = NetworkMessageSerializer.EncodeTacticalUse(_sendBuffer, h, new ProtoTacticalUse
                {
                    TacticalIdx = tacticalIdx,
                    AimYaw = aimYaw
                });
                return SendReliableBuffer(h.Seq, len);
            }
        }

        private bool SendReliableEmpty(ProtoMsgType type)
        {
            if (State != NetworkConnectionState.Connected && type != ProtoMsgType.Leave) return false;
            if (!_session.IsSessionActive) return false;

            ProtoHeader h = BuildHeader(reliable: true);
            int len = NetworkMessageSerializer.EncodeEmptyReliable(_sendBuffer, h, type);
            return SendReliableBuffer(h.Seq, len);
        }

        private bool SendReliableBuffer(ushort seq, int len)
        {
            if (!_ackMgr.TrackReliable(seq, _sendBuffer, len, _time.NowSeconds))
            {
                HandleDisconnect(DisconnectReason.ReliableQueueOverflow, allowReconnect: true);
                return false;
            }
            if (_transport.Send(_sendBuffer, len))
            {
                PacketsSentCount++;
                return true;
            }
            return false;
        }

        private bool StartHandshake()
        {
            _sequencer.Reset();
            _ackMgr.Reset();
            _helloSent = false;
            _joinSent = false;
            _timeouts.BeginHandshake(_time.NowSeconds);

            if (!_transport.Open(_remoteHost, _remotePort))
            {
                SetState(NetworkConnectionState.Failed, DisconnectReason.TransportError);
                return false;
            }

            SetState(NetworkConnectionState.Handshaking, DisconnectReason.None);
            SendHello();
            return true;
        }

        private void SendHello()
        {
            using (PerfMarkers.NetSend.Auto())
            {
                ProtoHeader h = BuildHeader(reliable: false);
                h.SessionId = 0;
                int len = NetworkMessageSerializer.EncodeHello(_sendBuffer, h);
                if (_transport.Send(_sendBuffer, len))
                {
                    PacketsSentCount++;
                    _helloSent = true;
                }
            }
        }

        private void SendJoin()
        {
            using (PerfMarkers.NetSend.Auto())
            {
                ProtoHeader h = BuildHeader(reliable: true);
                h.SessionId = 0;
                int len = NetworkMessageSerializer.EncodeJoin(_sendBuffer, h, _cookieBuffer, _session.Ticket);
                if (!_ackMgr.TrackReliable(h.Seq, _sendBuffer, len, _time.NowSeconds))
                {
                    HandleDisconnect(DisconnectReason.ReliableQueueOverflow, allowReconnect: true);
                    return;
                }
                _joinSent = true;
                if (_transport.Send(_sendBuffer, len))
                {
                    PacketsSentCount++;
                }
            }
        }

        private void SendPing(double nowSec)
        {
            using (PerfMarkers.NetSend.Auto())
            {
                _lastPingClientNs = (ulong)(nowSec * 1_000_000_000.0);
                ProtoHeader h = BuildHeader(reliable: false);
                int len = NetworkMessageSerializer.EncodePing(_sendBuffer, h, new ProtoPing { ClientTimeNs = _lastPingClientNs });
                if (_transport.Send(_sendBuffer, len))
                {
                    PacketsSentCount++;
                }
            }
        }

        private void PumpIncoming(double nowSec)
        {
            using (PerfMarkers.NetReceive.Auto())
            {
                int guard = 0;
                while (guard++ < 128 && _transport.TryReceive(_recvBuffer, out int len))
                {
                    if (!NetworkMessageSerializer.TryDecodeHeader(_recvBuffer, len, out ProtoHeader h, out ProtoDecodeError err))
                    {
                        InvalidPacketCount++;
                        continue;
                    }

                    if (State == NetworkConnectionState.Connected &&
                        _session.IsSessionActive &&
                        h.SessionId != 0 &&
                        h.SessionId != _session.SessionId)
                    {
                        InvalidPacketCount++;
                        continue;
                    }

                    if (h.Seq != 0)
                    {
                        bool accepted = _sequencer.ProcessIncomingSeq(h.Seq, out bool isDup, out bool isStale);
                        if (!accepted)
                        {
                            if (isDup) DuplicatePacketCount++;
                            else if (isStale) InvalidPacketCount++;
                            continue;
                        }
                    }

                    PacketsReceivedCount++;
                    _timeouts.RecordPacketReceived(nowSec);
                    _ackMgr.ProcessAck(h.Ack, h.AckBits, nowSec);

                    DispatchMessage(in h, NetworkMessageSerializer.HeaderSize, h.PayloadLen, nowSec);
                }
            }
        }

        private void DispatchMessage(in ProtoHeader h, int payloadOffset, int payloadLen, double nowSec)
        {
            switch (h.Type)
            {
                case ProtoMsgType.Challenge:
                    if (NetworkMessageSerializer.TryDecodeChallenge(_recvBuffer, payloadOffset, payloadLen, _cookieBuffer))
                    {
                        SendJoin();
                    }
                    else
                    {
                        InvalidPacketCount++;
                    }
                    break;

                case ProtoMsgType.Welcome:
                    if (NetworkMessageSerializer.TryDecodeWelcome(_recvBuffer, payloadOffset, payloadLen, out ProtoWelcome w))
                    {
                        _session.OnWelcome(w);
                        _reconnect.Reset();
                        SetState(NetworkConnectionState.Connected, DisconnectReason.None);
                    }
                    else
                    {
                        InvalidPacketCount++;
                    }
                    break;

                case ProtoMsgType.Reject:
                    NetworkMessageSerializer.TryDecodeReject(_recvBuffer, payloadOffset, payloadLen, out _);
                    HandleDisconnect(DisconnectReason.ServerRejected, allowReconnect: false);
                    break;

                case ProtoMsgType.Kick:
                    NetworkMessageSerializer.TryDecodeKick(_recvBuffer, payloadOffset, payloadLen, out _);
                    HandleDisconnect(DisconnectReason.ServerKicked, allowReconnect: false);
                    break;

                case ProtoMsgType.Pong:
                    if (NetworkMessageSerializer.TryDecodePong(_recvBuffer, payloadOffset, payloadLen, out ProtoPong pong))
                    {
                        ulong nowNs = (ulong)(nowSec * 1_000_000_000.0);
                        _timeouts.OnPongReceived(pong.ClientTimeNs, pong.ServerTimeMs, nowNs);
                    }
                    break;

                case ProtoMsgType.ShotAck:
                    if (NetworkMessageSerializer.TryDecodeShotAck(_recvBuffer, payloadOffset, payloadLen, out ProtoShotAck ack))
                    {
                        _dispatcher.DispatchShotAck(ack);
                    }
                    break;

                case ProtoMsgType.DamageEvent:
                    if (NetworkMessageSerializer.TryDecodeDamageEvent(_recvBuffer, payloadOffset, payloadLen, out ProtoDamageEvent dmg))
                    {
                        _sync.ApplyDamageEvent(dmg);
                    }
                    break;

                case ProtoMsgType.Respawn:
                    if (NetworkMessageSerializer.TryDecodeRespawn(_recvBuffer, payloadOffset, payloadLen, out ProtoRespawn resp))
                    {
                        _sync.ApplyRespawn(resp);
                    }
                    break;

                case ProtoMsgType.MatchState:
                    if (NetworkMessageSerializer.TryDecodeMatchState(_recvBuffer, payloadOffset, payloadLen, ref _scratchMatchState))
                    {
                        _sync.ApplyMatchState(_scratchMatchState, nowSec);
                    }
                    break;

                case ProtoMsgType.PlayerState:
                    if (NetworkMessageSerializer.TryDecodePlayerState(_recvBuffer, payloadOffset, payloadLen, out ProtoPlayerState ps))
                    {
                        // Server broadcasts per-slot or embeds slot in upper bits if extended; fallback to slot 0 if single-slot
                        byte slot = (byte)(h.Flags >> 1);
                        _sync.ApplyRemotePlayerState(slot, ps, nowSec);
                    }
                    break;

                case ProtoMsgType.TacticalEvent:
                    if (NetworkMessageSerializer.TryDecodeTacticalEvent(_recvBuffer, payloadOffset, payloadLen, out ProtoTacticalEvent tac))
                    {
                        _dispatcher.DispatchTacticalEvent(tac);
                    }
                    break;

                default:
                    InvalidPacketCount++;
                    break;
            }
        }

        private void HandleDisconnect(DisconnectReason reason, bool allowReconnect)
        {
            _transport.Close();
            _session.Invalidate();

            if (allowReconnect && _reconnect.BeginReconnect(_time.NowSeconds))
            {
                SetState(NetworkConnectionState.Reconnecting, reason);
            }
            else
            {
                SetState(NetworkConnectionState.Failed, reason);
            }
        }

        private ProtoHeader BuildHeader(bool reliable)
        {
            return new ProtoHeader
            {
                Magic = NetworkMessageSerializer.Magic,
                Version = NetworkMessageSerializer.Version,
                Flags = reliable ? NetworkMessageSerializer.FlagReliable : (byte)0,
                SessionId = _session.SessionId,
                Seq = _sequencer.NextLocalSeq(),
                Ack = _sequencer.RemoteAck,
                AckBits = _sequencer.RemoteAckBits
            };
        }

        private void SetState(NetworkConnectionState next, DisconnectReason reason)
        {
            State = next;
            LastDisconnectReason = reason;
            _dispatcher.DispatchConnectionChanged(State, reason, RttMs);
        }
    }
}
