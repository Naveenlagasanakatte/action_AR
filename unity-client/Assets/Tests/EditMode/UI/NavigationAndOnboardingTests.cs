using LightWars.Core;
using LightWars.Meta;
using NUnit.Framework;

namespace LightWars.UI.Tests
{
    public sealed class NavigationAndOnboardingTests
    {
        [Test]
        public void Navigation_PreventsDuplicates_AndEnforcesSafetyGate()
        {
            var bus = new EventBus();
            var nav = new NavigationService(bus, ScreenId.HomeHub);

            Assert.IsFalse(nav.NavigateTo(ScreenId.HomeHub)); // Duplicate push blocked
            Assert.IsFalse(nav.NavigateTo(ScreenId.InGameHud)); // Safety gate required

            Assert.IsTrue(nav.NavigateTo(ScreenId.SafetyGate));
            nav.AcknowledgeSafetyGate();
            Assert.IsTrue(nav.NavigateTo(ScreenId.InGameHud));
            Assert.AreEqual(ScreenId.InGameHud, nav.CurrentScreen);

            Assert.IsTrue(nav.GoBack());
            Assert.AreEqual(ScreenId.SafetyGate, nav.CurrentScreen);

            nav.ClearTo(ScreenId.HomeHub);
            Assert.AreEqual(1, nav.StackDepth);
            Assert.IsFalse(nav.IsSafetyAcknowledged);
        }

        [Test]
        public void Onboarding_PersistsCompletion_SupportsSkipAndRestart()
        {
            var storage = new InMemorySettingsStorage();
            var bus = new EventBus();
            var ob1 = new OnboardingService(storage, bus);

            Assert.IsTrue(ob1.IsFirstRun);
            Assert.AreEqual(OnboardingStage.Welcome, ob1.CurrentStage);

            ob1.AdvanceStage();
            Assert.AreEqual(OnboardingStage.Permissions, ob1.CurrentStage);

            ob1.Skip();
            Assert.IsTrue(ob1.IsCompleted);
            Assert.IsFalse(ob1.IsFirstRun);

            // Reload from storage -> stays completed
            var ob2 = new OnboardingService(storage, bus);
            Assert.IsTrue(ob2.IsCompleted);

            ob2.Restart();
            Assert.IsFalse(ob2.IsCompleted);
            Assert.AreEqual(OnboardingStage.Welcome, ob2.CurrentStage);
        }
    }
}
