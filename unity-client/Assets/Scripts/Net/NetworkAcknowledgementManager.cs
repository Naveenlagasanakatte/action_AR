using System;

namespace LightWars.Net
{
    /// <summary>
    /// Bounded (capacity 64) reliable packet retransmission manager matching Phase 8 server RTO/retry rules:
    /// RTO = max(100 ms, 2 * sRTT), max 8 retries. Zero-allocation after construction.
    /// </summary>
    public sealed class NetworkAcknowledgementManager
    {
        public const int MaxReliableQueue = 64;
        public const int MaxRetries = 8;
        public const double MinRtoSeconds = 0.100;

        private struct PendingPacket
        {
            public bool Active;
            public ushort Seq;
            public byte[] Buffer;
            public int Length;
            public double FirstSentSec;
            public double LastSentSec;
            public int RetryCount;
        }

        private readonly PendingPacket[] _slots = new PendingPacket[MaxReliableQueue];
        private int _activeCount;
        private double _smoothedRttSec = 0.050;
        private bool _hasRttSample;

        public int PendingCount => _activeCount;
        public double SmoothedRttMs => _smoothedRttSec * 1000.0;
        public double CurrentRtoSeconds => Math.Max(MinRtoSeconds, 2.0 * _smoothedRttSec);

        public NetworkAcknowledgementManager()
        {
            for (int i = 0; i < MaxReliableQueue; i++)
            {
                _slots[i].Buffer = new byte[NetworkMessageSerializer.MaxDatagram];
            }
        }

        public void Reset()
        {
            for (int i = 0; i < MaxReliableQueue; i++)
            {
                _slots[i].Active = false;
                _slots[i].Length = 0;
                _slots[i].RetryCount = 0;
            }
            _activeCount = 0;
            _smoothedRttSec = 0.050;
            _hasRttSample = false;
        }

        /// <summary>
        /// Tracks a reliable packet for retransmission. Returns false on queue overflow.
        /// </summary>
        public bool TrackReliable(ushort seq, byte[] data, int length, double nowSec)
        {
            if (length <= 0 || length > NetworkMessageSerializer.MaxDatagram) return false;
            if (_activeCount >= MaxReliableQueue) return false;

            for (int i = 0; i < MaxReliableQueue; i++)
            {
                if (!_slots[i].Active)
                {
                    _slots[i].Active = true;
                    _slots[i].Seq = seq;
                    Buffer.BlockCopy(data, 0, _slots[i].Buffer, 0, length);
                    _slots[i].Length = length;
                    _slots[i].FirstSentSec = nowSec;
                    _slots[i].LastSentSec = nowSec;
                    _slots[i].RetryCount = 0;
                    _activeCount++;
                    return true;
                }
            }
            return false;
        }

        public void ProcessAck(ushort ack, uint ackBits, double nowSec)
        {
            for (int i = 0; i < MaxReliableQueue; i++)
            {
                if (!_slots[i].Active) continue;

                ushort seq = _slots[i].Seq;
                bool acked = false;
                if (seq == ack)
                {
                    acked = true;
                }
                else if (!PacketSequencer.SeqGreater(seq, ack))
                {
                    ushort diff = PacketSequencer.SeqDiff(ack, seq);
                    if (diff >= 1 && diff <= 32)
                    {
                        uint mask = 1u << (diff - 1);
                        if ((ackBits & mask) != 0)
                        {
                            acked = true;
                        }
                    }
                }

                if (acked)
                {
                    if (_slots[i].RetryCount == 0)
                    {
                        double rtt = Math.Max(0.001, nowSec - _slots[i].FirstSentSec);
                        _smoothedRttSec = _hasRttSample
                            ? (_smoothedRttSec * 0.875 + rtt * 0.125)
                            : rtt;
                        _hasRttSample = true;
                    }
                    _slots[i].Active = false;
                    _activeCount--;
                }
            }
        }

        /// <summary>
        /// Invokes <paramref name="resendAction"/> for each timed-out packet.
        /// Returns false if any packet exceeded <see cref="MaxRetries"/>.
        /// </summary>
        public bool CollectRetransmits(double nowSec, Action<byte[], int> resendAction)
        {
            double rto = CurrentRtoSeconds;
            for (int i = 0; i < MaxReliableQueue; i++)
            {
                if (!_slots[i].Active) continue;
                if (nowSec - _slots[i].LastSentSec < rto) continue;

                if (_slots[i].RetryCount >= MaxRetries)
                {
                    return false;
                }

                _slots[i].RetryCount++;
                _slots[i].LastSentSec = nowSec;
                resendAction?.Invoke(_slots[i].Buffer, _slots[i].Length);
            }
            return true;
        }
    }
}
