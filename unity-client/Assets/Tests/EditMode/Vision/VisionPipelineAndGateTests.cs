using LightWars.Core;
using LightWars.Vision.Editor;
using NUnit.Framework;

namespace LightWars.Vision.Tests
{
    public class VisionPipelineAndGateTests
    {
        [Test]
        public void ModelLicenseGate_RejectsEmptyDenylistedAndBadSha()
        {
            Assert.IsFalse(ModelLicenseGate.ValidateConfig("", "abc", "abc", out _));
            Assert.IsFalse(ModelLicenseGate.ValidateConfig("AGPL-3.0", "abc", "abc", out _));
            Assert.IsFalse(ModelLicenseGate.ValidateConfig("GPL-3.0", "abc", "abc", out _));
            Assert.IsFalse(ModelLicenseGate.ValidateConfig("CC-BY-NC-4.0", "abc", "abc", out _));
            Assert.IsFalse(ModelLicenseGate.ValidateConfig("CC-BY-NC-SA-4.0", "abc", "abc", out _));
            Assert.IsFalse(ModelLicenseGate.ValidateConfig("Apache-2.0", "abc", "def", out _));
            Assert.IsTrue(ModelLicenseGate.ValidateConfig("Apache-2.0", "abc123", "ABC123", out _));
        }

        [Test]
        public void NullDetector_ReportsUnavailable_AndLatencyRecorderComputesPercentiles()
        {
            using var nullDet = new NullPersonDetector();
            Assert.AreEqual(DetectorState.Unavailable, nullDet.State);

            var rec = new StageLatencyRecorder();
            for (int i = 1; i <= 100; i++) rec.Record(VisionStage.Resolve, i * 0.01f);
            rec.GetPercentiles(VisionStage.Resolve, out float p50, out float p95, out float p99);
            Assert.Greater(p95, p50);
            Assert.GreaterOrEqual(p99, p95);
        }

        [Test]
        [Category("RequiresModel")]
        public void SentisDetector_RealModelSmokeTest()
        {
            Assume.That(false, "No .sentis/.onnx model asset committed in Phase 5; supply an Apache-2.0 model to run.");
        }
    }
}
