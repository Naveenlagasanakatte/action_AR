using System;
using NUnit.Framework;

namespace LightWars.Core.Tests
{
    public class EventBusTests
    {
        private readonly struct SampleEvent
        {
            public readonly int Code;
            public SampleEvent(int code) { Code = code; }
        }

        [Test]
        public void SubscribeAndPublish_DeliversTypedStructEvent()
        {
            var bus = new EventBus();
            int received = 0;

            bus.Subscribe<SampleEvent>(e => received = e.Code);
            bus.Publish(new SampleEvent(99));

            Assert.AreEqual(99, received);
        }

        [Test]
        public void UnsubscribeMidDispatch_DoesNotThrowAndStopsSubsequentCalls()
        {
            var bus = new EventBus();
            int secondCallCount = 0;
            Action<SampleEvent> secondHandler = null;
            secondHandler = _ => secondCallCount++;

            Action<SampleEvent> firstHandler = null;
            firstHandler = _ =>
            {
                bus.Unsubscribe(firstHandler);
                bus.Unsubscribe(secondHandler);
            };

            bus.Subscribe(firstHandler);
            bus.Subscribe(secondHandler);

            Assert.DoesNotThrow(() => bus.Publish(new SampleEvent(1)));
            Assert.AreEqual(0, secondCallCount);

            bus.Publish(new SampleEvent(2));
            Assert.AreEqual(0, secondCallCount);
        }

        [Test]
        public void Publish_AllocatesZeroHeapBytes()
        {
            var bus = new EventBus();
            int sum = 0;
            bus.Subscribe<SampleEvent>(e => sum += e.Code);

            // Warm up channel & JIT
            var evt = new SampleEvent(1);
            bus.Publish(in evt);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                bus.Publish(in evt);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.AreEqual(101, sum);
            Assert.AreEqual(0, after - before, "EventBus.Publish must allocate 0 bytes on the heap.");
        }
    }
}
