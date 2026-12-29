using LightWars.Core;
using NUnit.Framework;
using UnityEngine;

namespace LightWars.Combat.Solo.Tests
{
    public class PlayerVitalsAndScoringTests
    {
        [Test]
        public void PlayerVitals_ShieldFirstOverflowRegenAndSpawnProtection()
        {
            var bus = new EventBus();
            var vitals = new PlayerVitals(bus);

            // Spawn protection blocks damage
            vitals.ActivateSpawnProtection(2.0f);
            vitals.ApplyDamage(50f, Vector3.forward);
            Assert.AreEqual(50f, vitals.Shield, 0.001f);

            vitals.Tick(2.1f);
            // 70 damage hits 50 shield + overflows 20 to health -> 80 HP
            vitals.ApplyDamage(70f, Vector3.forward);
            Assert.AreEqual(0f, vitals.Shield, 0.001f);
            Assert.AreEqual(80f, vitals.Health, 0.001f);

            // Regen starts after 4s without damage
            vitals.Tick(3.5f);
            Assert.AreEqual(0f, vitals.Shield, 0.001f);
            vitals.Tick(1.5f);
            Assert.Greater(vitals.Shield, 0f);
        }

        [Test]
        public void ScoringSystem_ComboAndBonuses()
        {
            var scoring = new ScoringSystem();
            scoring.RecordKill(DroneKind.Scout, HitZone.Body, 1.0);      // 100 * 1.0 = 100
            scoring.RecordKill(DroneKind.Gunner, HitZone.HeadCore, 2.0); // 200 * 1.5 * 1.1 = 330
            scoring.RecordWaveCleared(2, noDamage: true);                // +200 +500
            Assert.AreEqual(1130, scoring.Score);
        }

        [Test]
        public void RunController_CountdownAndAutoPauseOnTrackingLoss()
        {
            var run = new RunController(new EventBus());
            run.StartRun();
            Assert.AreEqual(RunState.Countdown, run.State);

            run.Tick(3.1f, arIsTracking: true);
            Assert.AreEqual(RunState.Playing, run.State);

            run.Tick(2.1f, arIsTracking: false);
            Assert.AreEqual(RunState.Paused, run.State);

            run.Resume();
            Assert.AreEqual(RunState.Playing, run.State);
        }
    }
}
