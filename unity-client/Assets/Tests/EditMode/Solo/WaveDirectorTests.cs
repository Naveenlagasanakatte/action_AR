using System.Collections.Generic;
using LightWars.Core;
using NUnit.Framework;

namespace LightWars.Combat.Solo.Tests
{
    public class WaveDirectorTests
    {
        [Test]
        public void WaveDirector_EnforcesBudgetBossScheduleAndDeterminism()
        {
            var seqA = RunSequence(seed: 1234, waves: 5);
            var seqB = RunSequence(seed: 1234, waves: 5);

            CollectionAssert.AreEqual(seqA, seqB, "Identical seed must produce identical spawn sequence.");
            Assert.IsTrue(seqA.Contains(DroneKind.WardenBoss), "Wave 5 must spawn WardenBoss.");
        }

        [Test]
        public void WaveDirector_StopsSpawningOnRunEnded()
        {
            var wd = new WaveDirector(new SeededRandom(99), new EventBus());
            int spawned = 0;
            wd.OnSpawnRequested += _ => spawned++;

            wd.StartNextWave();
            wd.StopRun();
            wd.Tick(5f, 0, QualityTier.High);
            Assert.AreEqual(0, spawned);
        }

        private static List<DroneKind> RunSequence(int seed, int waves)
        {
            var bus = new EventBus();
            var wd = new WaveDirector(new SeededRandom(seed), bus);
            var spawned = new List<DroneKind>();
            int waveBudgetSpent = 0;
            wd.OnSpawnRequested += k =>
            {
                spawned.Add(k);
                waveBudgetSpent += WaveDirector.GetCost(k);
            };

            for (int w = 1; w <= waves; w++)
            {
                waveBudgetSpent = 0;
                wd.StartNextWave();
                Assert.AreEqual(w, wd.CurrentWave);
                for (int step = 0; step < 60; step++)
                {
                    wd.Tick(0.5f, 0, QualityTier.High);
                    // Stop before intermission auto-starts wave w+1.
                    if (wd.State == WaveState.Intermission) break;
                }
                Assert.LessOrEqual(waveBudgetSpent, WaveDirector.ComputeWaveBudget(w));
            }
            return spawned;
        }
    }
}
