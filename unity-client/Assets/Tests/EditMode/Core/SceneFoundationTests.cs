using NUnit.Framework;

namespace LightWars.Core.Tests
{
    public class SceneFoundationTests
    {
        [Test]
        public void SceneNames_MatchExpectedInitialFlow()
        {
            Assert.AreEqual("Bootstrap", SceneNames.Bootstrap);
            Assert.AreEqual("MainMenu", SceneNames.MainMenu);
            Assert.AreEqual("SoloArena", SceneNames.SoloArena);
            Assert.AreEqual("Results", SceneNames.Results);
        }

        [Test]
        public void SoloRunResultStore_RoundTripsAndClears()
        {
            var store = new SoloRunResultStore();
            Assert.IsFalse(store.LastResult.HasResult);

            store.SetResult(new SoloRunResult(1250, 3, 0.75f, "COMPLETED"));
            Assert.IsTrue(store.LastResult.HasResult);
            Assert.AreEqual(1250, store.LastResult.FinalScore);
            Assert.AreEqual(3, store.LastResult.WaveReached);
            Assert.AreEqual(0.75f, store.LastResult.Accuracy01, 0.0001f);
            Assert.AreEqual("COMPLETED", store.LastResult.OutcomeLabel);

            store.Clear();
            Assert.IsFalse(store.LastResult.HasResult);
        }

        [Test]
        public void Bootstrap_EnsureCoreServices_IsIdempotent()
        {
            var locator = new ServiceLocator();
            Bootstrap.EnsureCoreServices(locator);
            EventBus firstBus = locator.Get<EventBus>();
            ISoloRunResultStore firstStore = locator.Get<ISoloRunResultStore>();

            // Calling again must NOT throw or replace existing registered services.
            Bootstrap.EnsureCoreServices(locator);
            Assert.AreSame(firstBus, locator.Get<EventBus>());
            Assert.AreSame(firstStore, locator.Get<ISoloRunResultStore>());
        }
    }
}
