using LightWars.AR.Lighting;
using LightWars.Core;
using NUnit.Framework;

namespace LightWars.AR.Tests
{
    public class LightMonitorTests
    {
        [Test]
        public void Hysteresis_PreventsFlickerAndFiresOncePerTransition()
        {
            var bus = new EventBus();
            int lowCount = 0;
            int restoredCount = 0;
            bus.Subscribe<LowLightEvent>(_ => lowCount++);
            bus.Subscribe<LightRestoredEvent>(_ => restoredCount++);

            var proc = new LightMonitorProcessor(bus, enterThreshold: 0.20f, exitThreshold: 0.35f, minDwellSeconds: 1.0f);

            // Brief dip below enterThreshold (<1s dwell) should NOT trigger LowLight
            proc.ProcessSample(0.15f, null, null, null, null, null, 0.0);
            proc.ProcessSample(0.15f, null, null, null, null, null, 0.5);
            proc.ProcessSample(0.25f, null, null, null, null, null, 0.8); // Back above enterThreshold
            Assert.AreEqual(0, lowCount);

            // Sustained dip >= 1.0s triggers LowLight once
            proc.ProcessSample(0.15f, null, null, null, null, null, 1.0);
            proc.ProcessSample(0.15f, null, null, null, null, null, 2.1);
            Assert.AreEqual(1, lowCount);

            // Oscillation inside hysteresis band [0.20..0.35] must NOT restore
            proc.ProcessSample(0.30f, null, null, null, null, null, 3.5);
            Assert.AreEqual(0, restoredCount);

            // Sustained >= exitThreshold (0.35) for >= 1.0s triggers LightRestored once
            proc.ProcessSample(0.50f, null, null, null, null, null, 4.0);
            proc.ProcessSample(0.50f, null, null, null, null, null, 5.1);
            Assert.AreEqual(1, restoredCount);
        }

        [Test]
        public void IosLumensFallback_NormalizesMonotonically()
        {
            float dark = LightMonitorProcessor.NormalizeIosLumens(10f);
            float indoor = LightMonitorProcessor.NormalizeIosLumens(400f);
            float sun = LightMonitorProcessor.NormalizeIosLumens(2000f);

            Assert.Greater(indoor, dark);
            Assert.Greater(sun, indoor);
            Assert.AreEqual(1.0f, sun, 0.001f);
        }
    }
}
