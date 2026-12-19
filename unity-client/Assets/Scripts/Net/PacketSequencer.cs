namespace LightWars.Net
{
    /// <summary>
    /// Gaffer-style 16-bit sequence tracking with wraparound-safe comparison
    /// and a 32-bit acknowledgement bitfield.
    /// </summary>
    public sealed class PacketSequencer
    {
        private ushort _localSeq;
        private bool _hasRemote;
        private ushort _remoteSeq;
        private uint _ackBits;

        public ushort CurrentLocalSeq => _localSeq;
        public ushort RemoteAck => _remoteSeq;
        public uint RemoteAckBits => _ackBits;
        public bool HasRemoteSeq => _hasRemote;

        public ushort NextLocalSeq()
        {
            _localSeq++;
            if (_localSeq == 0) _localSeq = 1; // Reserve 0 as unset if desired, wraps cleanly
            return _localSeq;
        }

        public static bool SeqGreater(ushort a, ushort b)
        {
            return (a > b && a - b <= 32768) || (a < b && b - a > 32768);
        }

        public static ushort SeqDiff(ushort newer, ushort older)
        {
            return (ushort)(newer - older);
        }

        public void Reset()
        {
            _localSeq = 0;
            _hasRemote = false;
            _remoteSeq = 0;
            _ackBits = 0;
        }

        /// <summary>
        /// Records an incoming sequence number.
        /// Returns false if the packet is a duplicate or older than the 32-packet window.
        /// </summary>
        public bool ProcessIncomingSeq(ushort seq, out bool isDuplicate, out bool isStale)
        {
            isDuplicate = false;
            isStale = false;

            if (!_hasRemote)
            {
                _hasRemote = true;
                _remoteSeq = seq;
                _ackBits = 0;
                return true;
            }

            if (seq == _remoteSeq)
            {
                isDuplicate = true;
                return false;
            }

            if (SeqGreater(seq, _remoteSeq))
            {
                ushort shift = SeqDiff(seq, _remoteSeq);
                if (shift >= 32)
                {
                    _ackBits = 0;
                    if (shift == 32)
                    {
                        _ackBits = 1u << 31;
                    }
                }
                else
                {
                    _ackBits = (_ackBits << shift) | (1u << (shift - 1));
                }
                _remoteSeq = seq;
                return true;
            }

            ushort diff = SeqDiff(_remoteSeq, seq);
            if (diff > 32)
            {
                isStale = true;
                return false;
            }

            uint mask = 1u << (diff - 1);
            if ((_ackBits & mask) != 0)
            {
                isDuplicate = true;
                return false;
            }

            _ackBits |= mask;
            return true;
        }
    }
}
