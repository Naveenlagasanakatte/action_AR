using System;
using LightWars.Core;
using NUnit.Framework;

namespace LightWars.Perf.PlayModeTests
{
    public class ZeroGcSteadyStateTests
    {
        [Test]
        [Category("PlayMode")]
        public void FrameStatsWindow_ZeroAllocInSteadyState()
        {
            var win = new FrameStatsWindow();
            win.RecordFrame(16.0f, 5.0f, 6.0f, 7.0f);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++)
            {
                win.RecordFrame(16.0f, 5.0f, 6.0f, 7.0f);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(0, after - before);
        }
    }
}
