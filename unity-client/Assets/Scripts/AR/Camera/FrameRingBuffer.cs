using System;
using Unity.Collections;

namespace LightWars.AR.Camera
{
    /// <summary>
    /// Fixed-capacity ring buffer with preallocated NativeArray<byte> slots,
    /// single-producer / multiple-reader support, drop-oldest policy, and zero GC after warm-up.
    /// </summary>
    public sealed class FrameRingBuffer : IDisposable
    {
        private readonly NativeArray<byte>[] _slots;
        private readonly CapturedFrame[] _meta;
        private readonly bool[] _occupied;
        private readonly object _lock = new object();

        private int _writeHead;
        private int _count;
        private bool _disposed;

        public int Capacity { get; }
        public int SlotByteLength { get; }
        public long TotalWrites { get; private set; }
        public long TotalDrops { get; private set; }

        public int Count
        {
            get
            {
                lock (_lock) return _count;
            }
        }

        public FrameRingBuffer(int capacity, int slotByteLength)
        {
            if (capacity < 2) throw new ArgumentOutOfRangeException(nameof(capacity), "Ring capacity must be >= 2.");
            if (slotByteLength <= 0) throw new ArgumentOutOfRangeException(nameof(slotByteLength), "Slot size must be > 0.");

            Capacity = capacity;
            SlotByteLength = slotByteLength;
            _slots = new NativeArray<byte>[capacity];
            _meta = new CapturedFrame[capacity];
            _occupied = new bool[capacity];

            for (int i = 0; i < capacity; i++)
            {
                _slots[i] = new NativeArray<byte>(slotByteLength, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            }
        }

        public int Write(NativeArray<byte> pixels, in CapturedFrame metaWithoutSlot)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(FrameRingBuffer));
            if (!pixels.IsCreated || pixels.Length != SlotByteLength)
            {
                throw new ArgumentException($"Expected {SlotByteLength} bytes, got {(pixels.IsCreated ? pixels.Length : 0)}.");
            }

            lock (_lock)
            {
                int slotIdx = _writeHead;
                NativeArray<byte>.Copy(pixels, _slots[slotIdx], SlotByteLength);

                if (_occupied[slotIdx])
                {
                    TotalDrops++;
                }
                else
                {
                    _occupied[slotIdx] = true;
                    _count++;
                }

                _meta[slotIdx] = new CapturedFrame(
                    slotIdx,
                    metaWithoutSlot.Width,
                    metaWithoutSlot.Height,
                    metaWithoutSlot.CameraPose,
                    metaWithoutSlot.Intrinsics,
                    metaWithoutSlot.TimestampNs,
                    metaWithoutSlot.FrameIndex,
                    metaWithoutSlot.Orientation);

                _writeHead = (_writeHead + 1) % Capacity;
                TotalWrites++;
                return slotIdx;
            }
        }

        public bool TryGetLatest(out CapturedFrame frame, out NativeArray<byte> pixels)
        {
            lock (_lock)
            {
                if (_disposed || _count == 0)
                {
                    frame = default;
                    pixels = default;
                    return false;
                }

                int latestIdx = (_writeHead - 1 + Capacity) % Capacity;
                frame = _meta[latestIdx];
                pixels = _slots[latestIdx];
                return true;
            }
        }

        public bool TryGetByTimestamp(long timestampNs, out CapturedFrame frame, out NativeArray<byte> pixels)
        {
            lock (_lock)
            {
                if (_disposed || _count == 0)
                {
                    frame = default;
                    pixels = default;
                    return false;
                }

                for (int i = 0; i < Capacity; i++)
                {
                    if (_occupied[i] && _meta[i].TimestampNs == timestampNs)
                    {
                        frame = _meta[i];
                        pixels = _slots[i];
                        return true;
                    }
                }

                frame = default;
                pixels = default;
                return false;
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                for (int i = 0; i < _slots.Length; i++)
                {
                    if (_slots[i].IsCreated)
                    {
                        _slots[i].Dispose();
                    }
                }
            }
        }
    }
}
