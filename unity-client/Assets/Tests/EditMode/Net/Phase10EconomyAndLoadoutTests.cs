using System.Collections.Generic;
using System.Threading.Tasks;
using LightWars.Combat;
using LightWars.Core;
using LightWars.Meta;
using NUnit.Framework;

namespace LightWars.Net.Tests
{
    public sealed class Phase10EconomyAndLoadoutTests
    {
        private sealed class FakeTimeSource : ITimeSource
        {
            public double NowSeconds { get; set; }
        }

        [Test]
        public void TacticalController_EnforcesChargesAndCooldowns_AndServerOverride()
        {
            var time = new FakeTimeSource { NowSeconds = 10.0 };
            var bus = new EventBus();
            var events = new List<TacticalActivatedEvent>();
            bus.Subscribe<TacticalActivatedEvent>(e => events.Add(e));

            var ctrl = new TacticalItemController(time, bus, isMultiplayer: false);
            ctrl.Configure(TacticalItemType.EmpGrenade, charges: 2, cooldownSeconds: 12f);

            Assert.IsTrue(ctrl.TryActivate());
            Assert.AreEqual(1, ctrl.ChargesRemaining);
            Assert.AreEqual(TacticalUseResult.Activated, events[0].Result);

            // Immediate second attempt blocked by cooldown
            time.NowSeconds = 12.0;
            Assert.IsFalse(ctrl.TryActivate());
            Assert.AreEqual(TacticalUseResult.Cooldown, events[1].Result);

            // After cooldown -> succeeds and consumes final charge
            time.NowSeconds = 22.0;
            Assert.IsTrue(ctrl.TryActivate());
            Assert.AreEqual(0, ctrl.ChargesRemaining);

            // No charges left
            time.NowSeconds = 40.0;
            Assert.IsFalse(ctrl.TryActivate());
            Assert.AreEqual(TacticalUseResult.NoCharge, events[3].Result);
        }

        [Test]
        public void IapService_TransitionsThroughVerificationBeforeGrant()
        {
            var bus = new EventBus();
            var history = new List<PurchaseLifecycleState>();
            bus.Subscribe<PurchaseStateChangedEvent>(e => history.Add(e.State));

            var svc = new IapService(
                new SandboxStoreBridge(),
                (plat, prod, tx, tok) => Task.FromResult((true, "granted", (string)null)),
                bus);

            PurchaseLifecycleState finalState = svc.InitiatePurchaseAsync("com.lightwars.skin.solar_flare").GetAwaiter().GetResult();
            Assert.AreEqual(PurchaseLifecycleState.Granted, finalState);
            Assert.AreEqual(new[] { PurchaseLifecycleState.Pending, PurchaseLifecycleState.Verification, PurchaseLifecycleState.Granted }, history);
        }

        [Test]
        public void IapService_RejectsWhenServerVerificationFails()
        {
            var bus = new EventBus();
            var svc = new IapService(
                new SandboxStoreBridge(),
                (plat, prod, tx, tok) => Task.FromResult((false, "rejected", "Bad signature")),
                bus);

            PurchaseLifecycleState finalState = svc.InitiatePurchaseAsync("com.lightwars.skin.solar_flare").GetAwaiter().GetResult();
            Assert.AreEqual(PurchaseLifecycleState.Rejected, finalState);
        }
    }
}
