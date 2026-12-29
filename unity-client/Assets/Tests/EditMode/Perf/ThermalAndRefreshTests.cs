using System.Collections.Generic;
using LightWars.Core;
using LightWars.Platform;
using LightWars.Vision;
using NUnit.Framework;

namespace LightWars.Perf.Tests
{
    public class ThermalAndRefreshTests
    {
        [Test]
        public void ThermalNormalization_HandlesPlatformsUnknownAndApi24Fallback()
        {
            Assert.AreEqual(ThermalLevel.None, ThermalNormalization.FromIosThermalState(0));
            Assert.AreEqual(ThermalLevel.Critical, ThermalNormalization.FromIosThermalState(99));
            Assert.AreEqual(ThermalLevel.Moderate, ThermalNormalization.FromAndroidThermalStatus(2));
            Assert.AreEqual(ThermalLevel.Critical, ThermalNormalization.FromAndroidThermalStatus(-1));
            Assert.AreEqual(ThermalLevel.Severe, ThermalNormalization.FromBatteryTempFallback(42.5f));
        }

        [Test]
        public void RefreshRateSteps_AvoidJudderAndCapAt60()
        {
            CollectionAssert.AreEqual(new[] { 60, 30 }, QualityLadder.BuildRefreshRateSteps(60));
            CollectionAssert.AreEqual(new[] { 60, 45, 30 }, QualityLadder.BuildRefreshRateSteps(90));
            CollectionAssert.AreEqual(new[] { 60, 40, 30 }, QualityLadder.BuildRefreshRateSteps(120));
        }

        [Test]
        public void MlRateApplier_ScalesStaleDetectionLimitWithRate()
        {
            // 15 Hz -> 1.5 * 66.7 + 12 = 112 -> clamped to 150 ms
            Assert.AreEqual(150f, MlRateApplier.ComputeScaledMaxAgeMs(15f, 12f), 0.1f);
            // 10 Hz -> 1.5 * 100 + 12 = 162 ms
            Assert.AreEqual(162f, MlRateApplier.ComputeScaledMaxAgeMs(10f, 12f), 0.1f);
            // 6 Hz -> 1.5 * 166.7 + 12 = 262 ms
            Assert.AreEqual(262f, MlRateApplier.ComputeScaledMaxAgeMs(6f, 12f), 0.5f);
        }

        [Test]
        public void PerfMarkers_AllStageNamesUniqueAndPresent()
        {
            var set = new HashSet<string>(PerfMarkers.AllStageNames);
            Assert.AreEqual(16, PerfMarkers.AllStageNames.Length);
            Assert.AreEqual(16, set.Count);
        }
    }
}
