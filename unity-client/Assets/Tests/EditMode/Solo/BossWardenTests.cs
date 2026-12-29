using NUnit.Framework;

namespace LightWars.Combat.Solo.Tests
{
    public class BossWardenTests
    {
        [Test]
        public void BossWarden_TransitionsPhasesAtExactThresholdsWithoutLosingDamage()
        {
            var boss = new BossWardenController();
            int scoutsSummoned = 0;
            boss.OnSummonScoutsRequested += () => scoutsSummoned++;

            // 1500 * 0.66 = 990 HP. Deal 520 damage -> 980 HP (threshold-crossing hit applies full 520!)
            boss.ApplyDamage(520f, hitWeakPoint: true, isFrontalHit: true);
            Assert.AreEqual(980f, boss.CurrentHp, 0.001f);
            Assert.AreEqual(BossPhase.Phase2, boss.CurrentPhase);
            Assert.IsTrue(boss.IsInvulnerable);
            Assert.AreEqual(1, scoutsSummoned);

            // Invulnerability blocks damage during 1.5s transition
            Assert.IsFalse(boss.ApplyDamage(100f, true, true));
            Assert.AreEqual(980f, boss.CurrentHp, 0.001f);

            boss.Tick(1.6f);
            Assert.IsFalse(boss.IsInvulnerable);

            // Phase 2 frontal shield blocks non-weak-point frontal hits
            Assert.IsFalse(boss.ApplyDamage(100f, hitWeakPoint: false, isFrontalHit: true));
            Assert.AreEqual(980f, boss.CurrentHp, 0.001f);

            // Weak point bypasses shield and crosses 33% (495 HP)
            boss.ApplyDamage(500f, hitWeakPoint: true, isFrontalHit: true);
            Assert.AreEqual(480f, boss.CurrentHp, 0.001f);
            Assert.AreEqual(BossPhase.Phase3, boss.CurrentPhase);
        }
    }
}
