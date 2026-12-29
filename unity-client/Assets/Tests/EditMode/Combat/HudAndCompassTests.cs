using System.Collections.Generic;
using LightWars.Core;
using LightWars.UI;
using NUnit.Framework;
using UnityEngine;

namespace LightWars.Combat.Tests
{
    public class HudAndCompassTests
    {
        private sealed class FakeTarget : ICompassTarget
        {
            public Vector3 WorldPosition { get; set; }
            public bool IsActive { get; set; } = true;
        }

        [Test]
        public void HudAreaBudget_LayoutUnderTwentyPercent_AndSafeAreaClamps()
        {
            var cfg = ScriptableObject.CreateInstance<HudLayoutConfig>();
            List<Rect> rects = cfg.GetChromeRects();
            Assert.IsTrue(HudAreaBudget.IsWithinBudget(rects, out float coverage));
            Assert.LessOrEqual(coverage, 0.20f);

            // Safe area clamping
            Rect clamped = HudAreaBudget.ClampToSafeArea(
                new Rect(0f, 0f, 1f, 0.1f),
                new Rect(0f, 100f, 1080f, 2200f),
                1080f, 2400f);
            Assert.GreaterOrEqual(clamped.yMin, 100f / 2400f - 1e-4f);

            Object.DestroyImmediate(cfg);
        }

        [Test]
        public void CompassModel_HandlesWrapAroundAndBehindTargets()
        {
            var targets = new List<ICompassTarget>
            {
                new FakeTarget { WorldPosition = new Vector3(1f, 0f, 10f) },  // slightly right
                new FakeTarget { WorldPosition = new Vector3(0f, 0f, -10f) }  // directly behind
            };

            var blips = new List<CompassBlip>();
            // Viewer facing slightly left of North (heading ~355 deg)
            Vector3 viewerFwd = Quaternion.Euler(0f, -5f, 0f) * Vector3.forward;
            CompassModel.EvaluateTargets(Vector3.zero, viewerFwd, targets, blips);

            Assert.AreEqual(2, blips.Count);
            Assert.IsFalse(blips[0].IsBehind);
            Assert.Greater(blips[0].RelativeAngleDeg, 0f);
            Assert.IsTrue(blips[1].IsBehind);
        }
    }
}
