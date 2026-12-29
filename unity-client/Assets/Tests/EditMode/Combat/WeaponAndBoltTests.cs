using LightWars.Combat.Editor;
using LightWars.Core;
using NUnit.Framework;
using UnityEngine;

namespace LightWars.Combat.Tests
{
    public class WeaponAndBoltTests
    {
        private sealed class FakeTime : ITimeSource
        {
            public double NowSeconds { get; set; }
        }

        private sealed class SpyImpactSink : IImpactSink
        {
            public int SparkCount { get; private set; }
            public void SpawnSpark(Vector3 position, Vector3 normal, Color hdrColor) => SparkCount++;
        }

        [Test]
        public void Spread_BloomsClampsAndRecovers()
        {
            var time = new FakeTime { NowSeconds = 0.0 };
            var bus = new EventBus();
            var fc = new FireController(time, bus, new NoOpShotSink());
            var wep = ScriptableObject.CreateInstance<WeaponDefinition>();
            wep.ConfigureForTesting("test", "Test", 10, 100, 10, 1000, FireMode.Auto,
                sBase: 0.5f, sPerShot: 2.0f, sRecov: 2.0f, sMax: 3.5f);
            fc.EquipWeapon(wep);

            fc.Tick(true, Pose.identity, default); // 0.5 + 2.0 = 2.5
            Assert.AreEqual(2.5f, fc.CurrentSpreadDeg, 0.001f);

            time.NowSeconds = 0.1;
            fc.Tick(true, Pose.identity, default); // recovers 0.2 -> 2.3 + 2.0 -> clamped 3.5
            Assert.AreEqual(3.5f, fc.CurrentSpreadDeg, 0.001f);

            time.NowSeconds = 2.1; // +2.0s * 2.0 deg/s = 4.0 recovery -> clamped at base 0.5
            fc.Tick(false, Pose.identity, default);
            Assert.AreEqual(0.5f, fc.CurrentSpreadDeg, 0.001f);

            UnityEngine.Object.DestroyImmediate(wep);
        }

        [Test]
        public void WeaponCatalogExporter_RoundTripsStarterWeapons()
        {
            WeaponCatalogEntry[] starter = WeaponCatalogExporter.GetDefaultStarterEntries();
            string json = WeaponCatalogExporter.SerializeCatalog(starter);
            WeaponCatalogRoot parsed = WeaponCatalogExporter.DeserializeCatalog(json);

            Assert.IsNotNull(parsed);
            Assert.AreEqual(3, parsed.weapons.Length);
            Assert.AreEqual("pistol", parsed.weapons[0].weaponId);
            Assert.AreEqual("smg", parsed.weapons[1].weaponId);
            Assert.AreEqual("rocket", parsed.weapons[2].weaponId);
        }

        [Test]
        public void BoltSystem_EnforcesCapacityAndTriggersImpactSparkOnEnd()
        {
            var go = new GameObject("BoltSystemTest");
            var bolts = go.AddComponent<BoltSystem>();
            var impact = new SpyImpactSink();
            bolts.InitializeForTesting(4, impact);

            for (int i = 0; i < 6; i++)
            {
                bolts.SpawnBolt(Vector3.zero, Vector3.forward * 10f, 50f, 20f, Color.cyan);
            }
            Assert.AreEqual(4, bolts.ActiveCount);

            // 10m at 50 m/s = 0.20s lifetime
            bolts.StepSimulation(0.25f);
            Assert.AreEqual(0, bolts.ActiveCount);
            Assert.AreEqual(4, impact.SparkCount);

            Object.DestroyImmediate(go);
        }
    }
}
