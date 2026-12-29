using System;
using LightWars.Core;
using NUnit.Framework;
using UnityEngine;

namespace LightWars.Combat.Tests
{
    public class FireControllerTests
    {
        private sealed class FakeTime : ITimeSource
        {
            public double NowSeconds { get; set; }
        }

        private sealed class SpyShotSink : IShotSink
        {
            public int Count { get; private set; }
            public void SubmitShot(in ShotFiredEvent shot) => Count++;
        }

        private static WeaponDefinition MakeWeapon(string id, int rateMs, int mag, int reloadMs, FireMode mode, bool autoRel = true, bool cancelable = false)
        {
            var w = ScriptableObject.CreateInstance<WeaponDefinition>();
            w.ConfigureForTesting(id, id, 20, rateMs, mag, reloadMs, mode, autoRel, cancelable);
            return w;
        }

        [Test]
        public void FireRateBoundary_AndNoBurstAfter500MsHitch()
        {
            var time = new FakeTime { NowSeconds = 1.0 };
            var bus = new EventBus();
            var sink = new SpyShotSink();
            var fc = new FireController(time, bus, sink);
            var smg = MakeWeapon("smg", 80, 30, 1800, FireMode.Auto);
            fc.EquipWeapon(smg);

            // Shot at t = 1.000
            fc.Tick(true, Pose.identity, new Ray(Vector3.zero, Vector3.forward));
            Assert.AreEqual(1, sink.Count);

            // t + 79 ms (rate - 1 ms) must NOT fire
            time.NowSeconds = 1.079;
            fc.Tick(true, Pose.identity, new Ray(Vector3.zero, Vector3.forward));
            Assert.AreEqual(1, sink.Count);

            // t + 80 ms must fire
            time.NowSeconds = 1.080;
            fc.Tick(true, Pose.identity, new Ray(Vector3.zero, Vector3.forward));
            Assert.AreEqual(2, sink.Count);

            // 500 ms frame hitch: at most ONE shot on resume, no burst catch-up
            time.NowSeconds = 1.580;
            fc.Tick(true, Pose.identity, new Ray(Vector3.zero, Vector3.forward));
            Assert.AreEqual(3, sink.Count);

            // Next tick 10 ms later must NOT fire (interval reset cleanly)
            time.NowSeconds = 1.590;
            fc.Tick(true, Pose.identity, new Ray(Vector3.zero, Vector3.forward));
            Assert.AreEqual(3, sink.Count);

            UnityEngine.Object.DestroyImmediate(smg);
        }

        [Test]
        public void SemiVsAuto_DryFire_AutoReload_AndReloadTiming()
        {
            var time = new FakeTime { NowSeconds = 0.0 };
            var bus = new EventBus();
            int dryFires = 0;
            int reloadsDone = 0;
            bus.Subscribe<DryFireEvent>(_ => dryFires++);
            bus.Subscribe<ReloadFinishedEvent>(_ => reloadsDone++);

            var sink = new SpyShotSink();
            var fc = new FireController(time, bus, sink);
            var pistol = MakeWeapon("pistol", 250, 1, 1200, FireMode.Semi, autoRel: false);
            fc.EquipWeapon(pistol);

            // Semi fires once on hold
            fc.Tick(true, Pose.identity, default);
            fc.Tick(true, Pose.identity, default);
            Assert.AreEqual(1, sink.Count);
            Assert.AreEqual(0, fc.CurrentAmmo);

            // Release and press again on empty -> DryFire
            fc.Tick(false, Pose.identity, default);
            time.NowSeconds = 0.3;
            fc.Tick(true, Pose.identity, default);
            Assert.AreEqual(1, dryFires);

            // Manual reload takes 1200 ms
            Assert.IsTrue(fc.TryStartReload());
            Assert.AreEqual(FireState.Reloading, fc.State);

            time.NowSeconds = 1.499;
            fc.Tick(false, Pose.identity, default);
            Assert.AreEqual(FireState.Reloading, fc.State);

            time.NowSeconds = 1.500;
            fc.Tick(false, Pose.identity, default);
            Assert.AreEqual(1, reloadsDone);
            Assert.AreEqual(1, fc.CurrentAmmo);

            UnityEngine.Object.DestroyImmediate(pistol);
        }

        [Test]
        public void Locked_ReloadCancel_AndWeaponSwapDuringReload()
        {
            var time = new FakeTime { NowSeconds = 0.0 };
            var bus = new EventBus();
            var sink = new SpyShotSink();
            var fc = new FireController(time, bus, sink);

            var cancelableWep = MakeWeapon("shotty", 200, 4, 1000, FireMode.Semi, autoRel: false, cancelable: true);
            fc.EquipWeapon(cancelableWep);
            fc.Tick(true, Pose.identity, default); // 3 left
            fc.Tick(false, Pose.identity, default);
            Assert.IsTrue(fc.TryStartReload());

            // Pressing trigger cancels reload when reloadCancelable == true and ammo > 0
            time.NowSeconds = 0.3;
            fc.Tick(true, Pose.identity, default);
            Assert.AreEqual(2, sink.Count);

            // Locked blocks all firing
            fc.SetLocked(true);
            time.NowSeconds = 1.0;
            fc.Tick(false, Pose.identity, default);
            fc.Tick(true, Pose.identity, default);
            Assert.AreEqual(2, sink.Count);

            // Weapon swap during reload resets state cleanly
            fc.SetLocked(false);
            fc.TryStartReload();
            var smg = MakeWeapon("smg", 80, 30, 1800, FireMode.Auto);
            fc.EquipWeapon(smg);
            Assert.AreEqual(FireState.Idle, fc.State);
            Assert.AreEqual(30, fc.CurrentAmmo);

            UnityEngine.Object.DestroyImmediate(cancelableWep);
            UnityEngine.Object.DestroyImmediate(smg);
        }
    }
}
