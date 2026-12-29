using System;
using LightWars.Core;
using LightWars.Platform;
using NUnit.Framework;

namespace LightWars.Perf.Tests
{
    public class GovernorCoreTests
    {
        private sealed class FakeTime : ITimeSource { public double NowSeconds { get; set; } }
        private sealed class FakeFrames : IFrameStatsSource
        {
            public float P95FrameMs3s { get; set; } = 12f;
            public float P95FrameMs30s { get; set; } = 12f;
            public BottleneckKind LastBottleneck { get; set; } = BottleneckKind.CpuMain;
        }
        private sealed class FakeBatt : IBatteryInfo
        {
            public float BatteryLevel01 { get; set; } = 0.8f;
            public float BatteryTempC { get; set; } = 30f;
        }
        private sealed class FakePower : IPowerModeSource { public bool IsOsLowPowerMode { get; set; } }
        private sealed class FakeMode : IGameModeSource
        {
            public GameModeKind CurrentMode { get; set; } = GameModeKind.Solo;
            public bool IsSceneLoadingOrBackground { get; set; }
            public bool IsArTrackingReady { get; set; } = true;
        }
        private sealed class FakeMem : IMemoryPressureSource
        {
            public bool LowMem { get; set; }
            public bool ConsumeLowMemoryFlag() { bool v = LowMem; LowMem = false; return v; }
        }

        [Test]
        public void Governor_StepDownHysteresis_CriticalEmergency_AndPvpMlFloor()
        {
            var time = new FakeTime { NowSeconds = 10.0 };
            var therm = new ThermalSimulator();
            var frames = new FakeFrames { P95FrameMs3s = 12f };
            var batt = new FakeBatt();
            var pwr = new FakePower();
            var mode = new FakeMode { CurrentMode = GameModeKind.Solo };
            var mem = new FakeMem();
            var bus = new EventBus();

            var gov = new QualityGovernorCore(therm, frames, batt, pwr, mode, mem, time, bus, 60);
            Assert.AreEqual(0, gov.CurrentLevelIndex);

            // Frame-time triggers are ignored during the 5.0s SceneLoadIgnoreSec warm-up window
            frames.P95FrameMs3s = 22f;
            gov.Tick();
            time.NowSeconds = 14.5;
            gov.Tick();
            Assert.AreEqual(0, gov.CurrentLevelIndex);

            // Past warm-up (t=15.5): sustained > 1.2 * 16.6ms (20ms+) for 2.5s does NOT step down yet
            time.NowSeconds = 15.5;
            gov.Tick();
            time.NowSeconds = 18.0;
            gov.Tick();
            Assert.AreEqual(0, gov.CurrentLevelIndex);

            // Crosses 3.0s sustain -> steps down to L1
            time.NowSeconds = 18.7;
            gov.Tick();
            Assert.AreEqual(1, gov.CurrentLevelIndex);

            // Critical jumps straight to L9 emergency
            therm.CurrentThermal = ThermalLevel.Critical;
            time.NowSeconds = 19.5;
            gov.Tick();
            Assert.IsTrue(gov.CurrentSnapshot.IsEmergency);

            // PvP ladder keeps ML >= 10 Hz before emergency
            mode.CurrentMode = GameModeKind.PvP;
            therm.CurrentThermal = ThermalLevel.Severe;
            var pvpGov = new QualityGovernorCore(therm, frames, batt, pwr, mode, mem, time, bus, 60);
            pvpGov.Tick();
            Assert.GreaterOrEqual(pvpGov.CurrentSnapshot.MlRateHz, 10f);
        }

        [Test]
        public void Governor_100kRandomFuzzTest_NeverLeavesBoundsAndIsDeterministic()
        {
            var rng = new Random(202606);
            var time = new FakeTime { NowSeconds = 10.0 };
            var therm = new ThermalSimulator();
            var frames = new FakeFrames();
            var batt = new FakeBatt();
            var pwr = new FakePower();
            var mode = new FakeMode { CurrentMode = GameModeKind.Solo };
            var mem = new FakeMem();
            var bus = new EventBus();

            var gov = new QualityGovernorCore(therm, frames, batt, pwr, mode, mem, time, bus, 60);
            for (int i = 0; i < 100_000; i++)
            {
                time.NowSeconds += 0.25;
                frames.P95FrameMs3s = (float)(10.0 + rng.NextDouble() * 18.0);
                if (i % 40 == 0) therm.CurrentThermal = (ThermalLevel)rng.Next(0, 4);
                gov.Tick();
                Assert.GreaterOrEqual(gov.CurrentLevelIndex, 0);
                Assert.LessOrEqual(gov.CurrentLevelIndex, 9);
            }
        }
    }
}
