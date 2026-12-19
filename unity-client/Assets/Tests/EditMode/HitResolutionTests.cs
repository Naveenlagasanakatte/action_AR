using LightWars.AR.Providers;
using LightWars.Core;
using NUnit.Framework;

namespace LightWars.Combat.Solo.Tests
{
    public class HitResolutionTests
    {
        [Test]
        public void HitResolution_ZoneMultipliersAndDepthOcclusionTolerance()
        {
            Assert.AreEqual(1.0f, SoloShotSink.GetZoneMultiplier(HitZone.Body), 0.001f);
            Assert.AreEqual(1.5f, SoloShotSink.GetZoneMultiplier(HitZone.HeadCore), 0.001f);
            Assert.AreEqual(2.5f, SoloShotSink.GetZoneMultiplier(HitZone.WeakPoint), 0.001f);

            var depth = new FakeDepthProvider { IsAvailable = true, ConstantDepthMeters = 3.0f };
            // Drone at 4.0m behind 3.0m wall -> blocked
            Assert.IsFalse(SoloShotSink.EvaluateHitAgainstDepth(depth, 4.0f, 0.15f));
            // Drone at 3.10m within 0.15m tolerance -> allowed
            Assert.IsTrue(SoloShotSink.EvaluateHitAgainstDepth(depth, 3.10f, 0.15f));

            // No-depth fallback -> allowed
            depth.IsAvailable = false;
            Assert.IsTrue(SoloShotSink.EvaluateHitAgainstDepth(depth, 4.0f, 0.15f));
        }
    }
}
