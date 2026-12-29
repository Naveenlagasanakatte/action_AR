using System.Reflection;
using LightWars.Combat;
using LightWars.Combat.Solo;
using LightWars.Core;
using NUnit.Framework;
using UnityEngine;

namespace LightWars.Combat.Solo.Tests
{
    public class SoloGameplayTests
    {
        private GameObject _host;
        private GameObject _camGo;
        private Camera _cam;
        private EventBus _bus;
        private SoloArenaController _ctrl;

        [SetUp]
        public void SetUp()
        {
            _bus = new EventBus();
            _host = new GameObject("SoloArenaTestHost");
            _camGo = new GameObject("TestCam");
            _cam = _camGo.AddComponent<Camera>();
            _camGo.transform.position = new Vector3(0f, 1.4f, 0f);
            _camGo.transform.forward = Vector3.forward;

            _ctrl = _host.AddComponent<SoloArenaController>();
            _ctrl.InitializeForTesting(_bus, _cam, seed: 42, loadResultsOnFinish: false);
        }

        [TearDown]
        public void TearDown()
        {
            if (_ctrl != null)
            {
                // EditMode DestroyImmediate does not invoke OnDestroy automatically.
                MethodInfo onDestroy = typeof(SoloArenaController).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic);
                onDestroy?.Invoke(_ctrl, null);
            }
            if (_host != null) Object.DestroyImmediate(_host);
            if (_camGo != null) Object.DestroyImmediate(_camGo);
        }

        [Test]
        public void RunController_VictoryDefeatAndDuplicateGuard()
        {
            var bus = new EventBus();
            int endedCount = 0;
            bus.Subscribe<RunEndedEvent>(_ => endedCount++);

            var run = new RunController(bus);
            run.StartRun();
            run.OnPlayerDied(100, 1, 0.5f);
            run.OnVictory(999, 5, 1.0f);
            run.OnPlayerDied(0, 0, 0f);

            Assert.AreEqual(1, endedCount);
            Assert.AreEqual(RunState.GameOver, run.State);

            run.StartRun();
            run.OnVictory(5000, 5, 0.8f);
            run.OnPlayerDied(0, 0, 0f);
            Assert.AreEqual(2, endedCount);
            Assert.AreEqual(RunState.Summary, run.State);
        }

        [Test]
        public void SoloArena_CountdownLocksWeapon_PlayingSpawnsWave1_NoFakeAr()
        {
            Assert.IsFalse(_ctrl.IsArTrackingActive);

            _ctrl.BeginNewRun();
            Assert.AreEqual(RunState.Countdown, _ctrl.Run.State);
            Assert.AreEqual(FireState.Locked, _ctrl.Fire.State);
            Assert.AreEqual(0, _ctrl.ActiveEnemyCount);

            // Firing during countdown must not consume ammo
            _bus.Publish(new FireInputEvent(true));
            _ctrl.StepSimulation(0.5f, true);
            _bus.Publish(new FireInputEvent(false));
            Assert.AreEqual(12, _ctrl.CurrentAmmo);

            // Finish 3s countdown -> Playing + Wave 1 spawns
            for (int i = 0; i < 6; i++) _ctrl.StepSimulation(0.5f, false);
            Assert.AreEqual(RunState.Playing, _ctrl.Run.State);
            Assert.AreEqual(1, _ctrl.Waves.CurrentWave);
            Assert.Greater(_ctrl.ActiveEnemyCount, 0);
            Assert.IsFalse(_ctrl.IsArTrackingActive);
        }

        [Test]
        public void SoloArena_KeyboardFireCooldownReloadAndAimHit()
        {
            _ctrl.BeginNewRun();
            for (int i = 0; i < 7; i++) _ctrl.StepSimulation(0.5f, false);
            Assert.AreEqual(RunState.Playing, _ctrl.Run.State);
            Assert.Greater(_ctrl.ActiveEnemyCount, 0);

            // Aim straight at an active enemy and fire via EventBus (same path as Space key).
            _camGo.transform.LookAt(_ctrl.GetFirstActiveEnemyPosition());
            _bus.Publish(new FireInputEvent(true));
            _ctrl.StepSimulation(0.05f, true);
            Assert.AreEqual(11, _ctrl.CurrentAmmo);
            Assert.AreEqual(1, _ctrl.ShotSink.ShotsFired);
            Assert.Greater(_ctrl.ShotSink.ShotsHit, 0);

            // Semi-auto cooldown blocks rapid duplicate shot within 250ms
            _ctrl.StepSimulation(0.05f, true);
            Assert.AreEqual(11, _ctrl.CurrentAmmo);

            // Release and wait past cooldown -> fires second shot
            _bus.Publish(new FireInputEvent(false));
            _ctrl.StepSimulation(0.30f, false);
            _bus.Publish(new FireInputEvent(true));
            _ctrl.StepSimulation(0.05f, true);
            Assert.AreEqual(10, _ctrl.CurrentAmmo);
            _bus.Publish(new FireInputEvent(false));

            // Reload via EventBus (same path as R key)
            _bus.Publish(new ReloadRequestedEvent());
            Assert.AreEqual(FireState.Reloading, _ctrl.Fire.State);
            _ctrl.StepSimulation(1.30f, false);
            Assert.AreEqual(12, _ctrl.CurrentAmmo);
            Assert.Greater(_ctrl.Accuracy01, 0f);
        }

        [Test]
        public void SoloArena_EnemyDefeatFlow_AndDuplicateProtection()
        {
            int endedEvents = 0;
            _bus.Subscribe<RunEndedEvent>(_ => endedEvents++);

            _ctrl.BeginNewRun();
            for (int i = 0; i < 7; i++) _ctrl.StepSimulation(0.5f, false);

            // Bypass spawn protection and kill player via PlayerVitals
            _ctrl.Vitals.Tick(PlayerVitals.SpawnProtectionSec + 0.1f);
            _ctrl.Vitals.ApplyDamage(200f, Vector3.forward * 3f);
            _ctrl.Vitals.ApplyDamage(200f, Vector3.forward * 3f);

            Assert.IsTrue(_ctrl.IsFinished);
            Assert.AreEqual("DEFEATED", _ctrl.LastOutcome);
            Assert.AreEqual(1, endedEvents);
        }

        [Test]
        public void SoloArena_RestartResetsAllGameplayState()
        {
            _ctrl.BeginNewRun();
            for (int i = 0; i < 7; i++) _ctrl.StepSimulation(0.5f, false);
            _ctrl.OnClickFire();
            _ctrl.StepSimulation(0.05f, true);
            Assert.Less(_ctrl.CurrentAmmo, 12);

            _ctrl.OnClickEndRun();
            Assert.IsTrue(_ctrl.IsFinished);

            _ctrl.BeginNewRun();
            Assert.IsFalse(_ctrl.IsFinished);
            Assert.AreEqual(12, _ctrl.CurrentAmmo);
            Assert.AreEqual(0, _ctrl.CurrentScore);
            Assert.AreEqual(0, _ctrl.EnemiesDestroyed);
            Assert.AreEqual(0, _ctrl.ActiveEnemyCount);
            Assert.AreEqual(RunState.Countdown, _ctrl.Run.State);
        }

        [Test]
        public void SoloArena_BossThreePhasesAndFrontalShield()
        {
            var boss = new BossWardenController();
            int phaseChanges = 0;
            int summons = 0;
            bool defeated = false;
            boss.OnPhaseChanged += _ => phaseChanges++;
            boss.OnSummonScoutsRequested += () => summons++;
            boss.OnBossDefeated += () => defeated = true;

            Assert.IsFalse(boss.ApplyDamage(600f, hitWeakPoint: false, isFrontalHit: true) && defeated);
            Assert.AreEqual(BossPhase.Phase2, boss.CurrentPhase);
            Assert.AreEqual(1, summons);

            boss.Tick(BossWardenController.TransitionInvulnSec + 0.1f);
            // Frontal body hit is blocked in Phase 2
            float hpBefore = boss.CurrentHp;
            Assert.IsFalse(boss.ApplyDamage(200f, hitWeakPoint: false, isFrontalHit: true));
            Assert.AreEqual(hpBefore, boss.CurrentHp, 0.001f);

            // Weak-point hit bypasses shield and triggers Phase 3
            boss.ApplyDamage(500f, hitWeakPoint: true, isFrontalHit: true);
            Assert.AreEqual(BossPhase.Phase3, boss.CurrentPhase);
            Assert.AreEqual(2, phaseChanges);

            boss.Tick(BossWardenController.TransitionInvulnSec + 0.1f);
            Assert.IsTrue(boss.ApplyDamage(1000f, hitWeakPoint: true, isFrontalHit: true));
            Assert.IsTrue(defeated);
        }

        [Test]
        public void SoloArena_AutoWeaponHoldToFireObeysCooldown_AndReleaseStopsShots()
        {
            var autoWeapon = ScriptableObject.CreateInstance<WeaponDefinition>();
            try
            {
                autoWeapon.ConfigureForTesting(
                    "smg_test", "Test Auto SMG", 12, rateMs: 100, mag: 20, relMs: 1000, FireMode.Auto,
                    autoReload: true, cancelable: false);

                _ctrl.InitializeForTesting(_bus, _cam, seed: 42, loadResultsOnFinish: false, weaponOverride: autoWeapon);
                _ctrl.BeginNewRun();
                for (int i = 0; i < 7; i++) _ctrl.StepSimulation(0.5f, false);
                Assert.AreEqual(RunState.Playing, _ctrl.Run.State);

                // First shot fires immediately when held
                _ctrl.StepSimulation(0.02f, true);
                Assert.AreEqual(1, _ctrl.ShotSink.ShotsFired);
                Assert.AreEqual(19, _ctrl.CurrentAmmo);

                // Within 100ms cooldown -> no extra shot
                _ctrl.StepSimulation(0.05f, true);
                Assert.AreEqual(1, _ctrl.ShotSink.ShotsFired);

                // Crossing 100ms cooldown while held -> second shot
                _ctrl.StepSimulation(0.05f, true);
                Assert.AreEqual(2, _ctrl.ShotSink.ShotsFired);

                // Crossing another 100ms while held -> third shot
                _ctrl.StepSimulation(0.10f, true);
                Assert.AreEqual(3, _ctrl.ShotSink.ShotsFired);

                // Release stops further shots even well past cooldown
                _ctrl.StepSimulation(0.50f, false);
                Assert.AreEqual(3, _ctrl.ShotSink.ShotsFired);
                Assert.AreEqual(17, _ctrl.CurrentAmmo);
            }
            finally
            {
                Object.DestroyImmediate(autoWeapon);
            }
        }

        [Test]
        public void SoloArena_SemiWeaponHoldToFire_FiresOncePerPress()
        {
            _ctrl.BeginNewRun();
            for (int i = 0; i < 7; i++) _ctrl.StepSimulation(0.5f, false);
            Assert.AreEqual(RunState.Playing, _ctrl.Run.State);
            Assert.AreEqual(FireMode.Semi, _ctrl.ActiveWeapon.FireMode);

            // Hold trigger continuously across multiple intervals well past 250ms cooldown
            _ctrl.StepSimulation(0.02f, true);
            for (int i = 0; i < 10; i++)
            {
                _ctrl.StepSimulation(0.10f, true);
            }

            Assert.AreEqual(1, _ctrl.ShotSink.ShotsFired);
            Assert.AreEqual(11, _ctrl.CurrentAmmo);

            // Releasing and pressing again fires a second shot
            _ctrl.StepSimulation(0.05f, false);
            _ctrl.StepSimulation(0.05f, true);
            Assert.AreEqual(2, _ctrl.ShotSink.ShotsFired);
            Assert.AreEqual(10, _ctrl.CurrentAmmo);
        }

        [Test]
        public void SoloArena_EndedRunAndReloadRestrictions_BlockAdditionalShots()
        {
            _ctrl.BeginNewRun();
            for (int i = 0; i < 7; i++) _ctrl.StepSimulation(0.5f, false);
            Assert.AreEqual(RunState.Playing, _ctrl.Run.State);

            // Consume 1 round then start reload
            _ctrl.StepSimulation(0.05f, true);
            Assert.AreEqual(1, _ctrl.ShotSink.ShotsFired);
            Assert.AreEqual(11, _ctrl.CurrentAmmo);

            _ctrl.OnClickReload();
            Assert.AreEqual(FireState.Reloading, _ctrl.Fire.State);

            // Trigger press/hold during reload must not fire
            _ctrl.StepSimulation(0.05f, false);
            _ctrl.StepSimulation(0.50f, true);
            Assert.AreEqual(1, _ctrl.ShotSink.ShotsFired);

            // Finish reload -> ammo restored
            _ctrl.StepSimulation(0.80f, false);
            Assert.AreEqual(12, _ctrl.CurrentAmmo);
            Assert.AreEqual(FireState.Idle, _ctrl.Fire.State);

            // Ending run blocks both OnClickFire and held StepSimulation input
            _ctrl.OnClickEndRun();
            Assert.IsTrue(_ctrl.IsFinished);
            _ctrl.OnClickFire();
            _ctrl.StepSimulation(0.20f, true);
            Assert.AreEqual(1, _ctrl.ShotSink.ShotsFired);
            Assert.AreEqual(12, _ctrl.CurrentAmmo);
        }

        [Test]
        public void SoloArena_EnemyBoltPool_InitializedRecreatedAndNoDuplicatesAcrossRestarts()
        {
            // Initial startup creates exactly 32 inactive pooled enemy bolt GameObjects
            Assert.AreEqual(32, CountEnemyBoltPoolObjects(out int activeInitial));
            Assert.AreEqual(0, activeInitial);

            // Repeated in-scene restarts must keep exactly 32 valid entries with zero leaks/duplicates
            for (int restart = 0; restart < 3; restart++)
            {
                _ctrl.BeginNewRun();
                Assert.AreEqual(32, CountEnemyBoltPoolObjects(out int activeAfterRestart));
                Assert.AreEqual(0, activeAfterRestart);
            }

            // Advance past countdown and let spawned drones complete telegraph and fire enemy bolts
            bool sawActiveBolt = false;
            for (int step = 0; step < 300; step++)
            {
                _ctrl.StepSimulation(0.1f, false);
                CountEnemyBoltPoolObjects(out int activeNow);
                if (activeNow > 0)
                {
                    sawActiveBolt = true;
                    break;
                }
            }

            Assert.IsTrue(sawActiveBolt, "Expected at least one active visible EnemyBoltPool GameObject after in-scene restart.");
            Assert.AreEqual(32, CountEnemyBoltPoolObjects(out _));
        }

        [Test]
        public void SoloArena_Restart_StopsAndUnsubscribesOldWaveDirector_NoDuplicateSpawns()
        {
            _ctrl.BeginNewRun();
            WaveDirector firstWaves = _ctrl.Waves;
            Assert.IsNotNull(firstWaves);

            // Mid-run restart must stop and unsubscribe old WaveDirector before replacing it
            _ctrl.BeginNewRun();
            WaveDirector secondWaves = _ctrl.Waves;
            Assert.AreNotSame(firstWaves, secondWaves);

            // Attempting to drive the old WaveDirector must not advance waves or spawn enemies
            firstWaves.StartNextWave();
            firstWaves.Tick(10f, currentlyAliveCount: 0, QualityTier.High);
            Assert.AreEqual(0, firstWaves.CurrentWave);
            Assert.AreEqual(0, _ctrl.ActiveEnemyCount);

            // New WaveDirector starts Wave 1 cleanly and emits deterministic spawn counts across restarts
            for (int i = 0; i < 7; i++) _ctrl.StepSimulation(0.5f, false);
            Assert.AreEqual(1, secondWaves.CurrentWave);
            int wave1CountAfterFirstRestart = _ctrl.ActiveEnemyCount;
            Assert.Greater(wave1CountAfterFirstRestart, 0);

            // Repeat restart twice and verify identical single-subscription Wave 1 start count
            _ctrl.BeginNewRun();
            _ctrl.BeginNewRun();
            WaveDirector finalWaves = _ctrl.Waves;
            Assert.AreNotSame(secondWaves, finalWaves);

            int waveStartedEvents = 0;
            _bus.Subscribe<WaveStartedEvent>(_ => waveStartedEvents++);
            for (int i = 0; i < 7; i++) _ctrl.StepSimulation(0.5f, false);

            Assert.AreEqual(1, finalWaves.CurrentWave);
            Assert.AreEqual(1, waveStartedEvents);
            Assert.AreEqual(wave1CountAfterFirstRestart, _ctrl.ActiveEnemyCount);

            // Driving previously replaced WaveDirector instances must still have zero effect
            secondWaves.StartNextWave();
            secondWaves.Tick(10f, currentlyAliveCount: 0, QualityTier.High);
            Assert.AreEqual(wave1CountAfterFirstRestart, _ctrl.ActiveEnemyCount);
        }

        private static int CountEnemyBoltPoolObjects(out int activeCount)
        {
            int total = 0;
            activeCount = 0;
            Transform[] allTransforms = Resources.FindObjectsOfTypeAll<Transform>();
            for (int i = 0; i < allTransforms.Length; i++)
            {
                GameObject go = allTransforms[i].gameObject;
                if (!go.scene.IsValid()) continue;
                if (go.name.StartsWith("EnemyBoltPool_"))
                {
                    total++;
                    if (go.activeSelf) activeCount++;
                }
            }
            return total;
        }
    }
}
