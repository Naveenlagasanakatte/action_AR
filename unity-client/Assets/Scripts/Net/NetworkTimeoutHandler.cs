using System;

namespace LightWars.Net
{
    /// <summary>
    /// Tracks connection idle timeout, handshake timeout, ping cadence, and clock sync.
    /// </summary>
    public sealed class NetworkTimeoutHandler
    {
        public double HandshakeTimeoutSec { get; set; } = 5.0;
        public double IdleTimeoutSec { get; set; } = 5.0;
        public double PingIntervalSec { get; set; } = 1.0;

        private double _handshakeStartSec;
        private double _lastReceivedSec;
        private double _lastPingSentSec;
        private double _smoothedRttMs = 50.0;
        private long _serverClockOffsetMs;
        private bool _hasClockSync;

        public double SmoothedRttMs => _smoothedRttMs;
        public long ServerClockOffsetMs => _serverClockOffsetMs;
        public bool HasClockSync => _hasClockSync;

        public void BeginHandshake(double nowSec)
        {
            _handshakeStartSec = nowSec;
            _lastReceivedSec = nowSec;
            _lastPingSentSec = nowSec;
        }

        public void RecordPacketReceived(double nowSec)
        {
            _lastReceivedSec = nowSec;
        }

        public bool IsHandshakeTimedOut(double nowSec)
        {
            return (nowSec - _handshakeStartSec) > HandshakeTimeoutSec;
        }

        public bool IsConnectionTimedOut(double nowSec)
        {
            return (nowSec - _lastReceivedSec) > IdleTimeoutSec;
        }

        public bool ShouldSendPing(double nowSec)
        {
            if (nowSec - _lastPingSentSec >= PingIntervalSec)
            {
                _lastPingSentSec = nowSec;
                return true;
            }
            return false;
        }

        public void OnPongReceived(ulong sentClientTimeNs, uint serverTimeMs, ulong currentClientTimeNs)
        {
            if (currentClientTimeNs >= sentClientTimeNs)
            {
                double rttMs = (currentClientTimeNs - sentClientTimeNs) / 1_000_000.0;
                _smoothedRttMs = _hasClockSync ? (_smoothedRttMs * 0.8 + rttMs * 0.2) : rttMs;
                long clientMs = (long)(currentClientTimeNs / 1_000_000UL);
                _serverClockOffsetMs = (long)serverTimeMs + (long)(rttMs * 0.5) - clientMs;
                _hasClockSync = true;
            }
        }
    }
}
