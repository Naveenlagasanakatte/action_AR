using System;
using System.Threading;
using System.Threading.Tasks;
using LightWars.AR.Camera;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARSubsystems;

namespace LightWars.AR.Tests
{
    public class FrameRingBufferTests
    {
        [Test]
        public void WraparoundAndDropOldest_PreservesLatestAndTimestampLookup()
        {
            const int byteLen = 16;
            using var ring = new FrameRingBuffer(capacity: 3, slotByteLength: byteLen);
            var src = new NativeArray<byte>(byteLen, Allocator.Temp);
            try
            {
                for (int i = 1; i <= 5; i++)
                {
                    src[0] = (byte)i;
                    var meta = new CapturedFrame(-1, 2, 2, Pose.identity, default(XRCameraIntrinsics), i * 1000L, i, ScreenOrientation.Portrait);
                    ring.Write(src, in meta);
                }
            }
            finally
            {
                src.Dispose();
            }

            Assert.AreEqual(3, ring.Count);
            Assert.AreEqual(2, ring.TotalDrops);

            Assert.IsTrue(ring.TryGetLatest(out CapturedFrame latest, out NativeArray<byte> latestPixels));
            Assert.AreEqual(5000L, latest.TimestampNs);
            Assert.AreEqual(5, latestPixels[0]);

            // Timestamp 1000 and 2000 were dropped; 3000 remains
            Assert.IsFalse(ring.TryGetByTimestamp(1000L, out _, out _));
            Assert.IsTrue(ring.TryGetByTimestamp(3000L, out CapturedFrame ts3, out _));
            Assert.AreEqual(3, ts3.FrameIndex);
        }

        [Test]
        public void Write_ZeroManagedAllocationsAfterWarmup()
        {
            const int byteLen = 64;
            using var ring = new FrameRingBuffer(capacity: 4, slotByteLength: byteLen);
            using var src = new NativeArray<byte>(byteLen, Allocator.Temp);
            var meta = new CapturedFrame(-1, 4, 4, Pose.identity, default, 100L, 1, ScreenOrientation.Portrait);

            ring.Write(src, in meta); // Warm-up

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 50; i++)
            {
                ring.Write(src, in meta);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.AreEqual(0, after - before);
        }

        [Test]
        public void ConcurrentProducerAndReader_DoesNotThrowOrCorrupt()
        {
            const int byteLen = 32;
            using var ring = new FrameRingBuffer(capacity: 4, slotByteLength: byteLen);

            var producer = Task.Run(() =>
            {
                var src = new NativeArray<byte>(byteLen, Allocator.Persistent);
                try
                {
                    for (int i = 1; i <= 200; i++)
                    {
                        src[0] = (byte)(i & 0xFF);
                        var meta = new CapturedFrame(-1, 2, 2, Pose.identity, default, i * 10L, i, ScreenOrientation.Portrait);
                        ring.Write(src, in meta);
                    }
                }
                finally
                {
                    src.Dispose();
                }
            });

            var reader = Task.Run(() =>
            {
                for (int i = 0; i < 200; i++)
                {
                    if (ring.TryGetLatest(out CapturedFrame f, out NativeArray<byte> p))
                    {
                        Assert.AreEqual((byte)(f.FrameIndex & 0xFF), p[0]);
                    }
                    Thread.Yield();
                }
            });

            Task.WaitAll(producer, reader);
            Assert.AreEqual(200, ring.TotalWrites);
        }
    }
}
