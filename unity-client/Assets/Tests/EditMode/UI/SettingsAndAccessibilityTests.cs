using LightWars.Core;
using LightWars.Meta;
using NUnit.Framework;
using UnityEngine;

namespace LightWars.UI.Tests
{
    public sealed class SettingsAndAccessibilityTests
    {
        [Test]
        public void Settings_ClampsInvalidValues_AndPersistsAcrossReload()
        {
            var storage = new InMemorySettingsStorage();
            var bus = new EventBus();
            var svc = new SettingsService(storage, bus);

            SettingsData dirty = SettingsData.CreateDefault();
            dirty.MasterVolume = 5.0f;
            dirty.TextScale = 9.0f;
            dirty.ButtonScale = 0.1f;
            dirty.LeftHandedLayout = true;
            dirty.HapticsEnabled = false;
            svc.Update(dirty);

            Assert.AreEqual(1.0f, svc.Current.MasterVolume);
            Assert.AreEqual(1.40f, svc.Current.TextScale);
            Assert.AreEqual(0.90f, svc.Current.ButtonScale);
            Assert.IsTrue(svc.Current.LeftHandedLayout);
            Assert.IsFalse(svc.Current.HapticsEnabled);

            var reloaded = new SettingsService(storage, bus);
            Assert.AreEqual(1.40f, reloaded.Current.TextScale);
            Assert.IsTrue(reloaded.Current.LeftHandedLayout);
        }

        [Test]
        public void Accessibility_NonColourBadgesAndLeftHandedMirror()
        {
            Assert.AreNotEqual(DesignTokens.GetTeamBadge(0), DesignTokens.GetTeamBadge(1));
            Color c0 = DesignTokens.GetTeamColor(0, ColourAssistMode.Deuteranopia);
            Color c1 = DesignTokens.GetTeamColor(1, ColourAssistMode.Deuteranopia);
            Assert.AreNotEqual(c0, c1);

            var r = new Rect(0.76f, 0.05f, 0.20f, 0.16f);
            Rect mirrored = HudLayoutConfig.MirrorIf(r, true);
            Assert.AreEqual(0.04f, mirrored.x, 0.001f);
        }
    }
}
