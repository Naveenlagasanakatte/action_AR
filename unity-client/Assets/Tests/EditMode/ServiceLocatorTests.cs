using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace LightWars.Core.Tests
{
    public class ServiceLocatorTests
    {
        private sealed class DummyService
        {
            public int Value { get; set; }
        }

        [Test]
        public void RegisterAndGet_ReturnsSameInstance()
        {
            var locator = new ServiceLocator();
            var instance = new DummyService { Value = 42 };

            locator.Register(instance);

            Assert.AreSame(instance, locator.Get<DummyService>());
            Assert.IsTrue(locator.TryGet(out DummyService found));
            Assert.AreSame(instance, found);
        }

        [Test]
        public void RegisterDuplicate_ThrowsInvalidOperationException()
        {
            var locator = new ServiceLocator();
            locator.Register(new DummyService());

            Assert.Throws<InvalidOperationException>(() => locator.Register(new DummyService()));
        }

        [Test]
        public void GetMissing_ThrowsKeyNotFoundException_AndTryGetReturnsFalse()
        {
            var locator = new ServiceLocator();

            Assert.IsFalse(locator.TryGet(out DummyService _));
            Assert.Throws<KeyNotFoundException>(() => locator.Get<DummyService>());
        }

        [Test]
        public void UnregisterAndClear_RemovesServices()
        {
            var locator = new ServiceLocator();
            locator.Register(new DummyService());

            Assert.IsTrue(locator.Unregister<DummyService>());
            Assert.IsFalse(locator.Unregister<DummyService>());

            locator.Register(new DummyService());
            locator.Clear();
            Assert.IsFalse(locator.TryGet(out DummyService _));
        }
    }
}
