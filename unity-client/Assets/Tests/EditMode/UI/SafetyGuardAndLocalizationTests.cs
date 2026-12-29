using LightWars.AR.Safety;
using LightWars.Core;
using LightWars.Meta;
using NUnit.Framework;

namespace LightWars.UI.Tests
{
    public sealed class SafetyGuardAndLocalizationTests
    {
        [Test]
        public void RuntimeSafetyGuard_HandlesTrackingLowLightThermalAndPause()
        {
            var bus = new EventBus();
            using var guard = new RuntimeSafetyGuard(bus);

            Assert.IsFalse(guard.IsGameplayBlocked);

            bus.Publish(new ARSessionGateStateChangedEvent(ARGateState.Lost, PermissionState.Granted));
            Assert.IsTrue(guard.IsGameplayBlocked);
            Assert.AreEqual(SafetyBlockReason.TrackingLost, guard.ActiveReason);

            bus.Publish(new ARSessionGateStateChangedEvent(ARGateState.Tracking, PermissionState.Granted));
            Assert.IsFalse(guard.IsGameplayBlocked);

            bus.Publish(new LowLightEvent(0.05f));
            Assert.IsTrue(guard.IsGameplayBlocked);
            Assert.AreEqual(SafetyBlockReason.LowLight, guard.ActiveReason);

            bus.Publish(new LightRestoredEvent(0.5f));
            Assert.IsFalse(guard.IsGameplayBlocked);

            bus.Publish(new HeatCriticalEvent(true));
            Assert.IsTrue(guard.IsGameplayBlocked);
            Assert.AreEqual(SafetyBlockReason.ThermalCritical, guard.ActiveReason);
            guard.ClearThermalBlock();

            guard.SetAppBackgrounded(true);
            Assert.AreEqual(SafetyBlockReason.AppBackgrounded, guard.ActiveReason);
            guard.ConfirmResumeAfterInterruption();
            Assert.IsFalse(guard.IsGameplayBlocked);
        }

        [Test]
        public void Localization_ResolvesEnglishAndPluralization_WithFallback()
        {
            var loc = new LocalizationService();
            Assert.AreEqual("LIGHT WARS AR", loc.Get("app.title"));
            Assert.AreEqual("1 Player", loc.FormatPlural("player.singular", "player.plural", 1));
            Assert.AreEqual("4 Players", loc.FormatPlural("player.singular", "player.plural", 4));

            loc.SetLocale("fr"); // Unsupported -> falls back to "en"
            Assert.AreEqual("en", loc.CurrentLocale);
            Assert.AreEqual("unknown.key", loc.Get("unknown.key"));
        }
    }
}
