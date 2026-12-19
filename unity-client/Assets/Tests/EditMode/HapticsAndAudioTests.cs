using LightWars.Core;
using NUnit.Framework;
using UnityEngine;

namespace LightWars.Combat.Tests
{
    public class HapticsAndAudioTests
    {
        [Test]
        public void NoRepeatSelector_NeverRepeatsAcross10000Draws()
        {
            var sel = new NoRepeatSelector(seed: 777);
            int prev = -1;
            for (int i = 0; i < 10000; i++)
            {
                int next = sel.Next(4);
                Assert.AreNotEqual(prev, next);
                prev = next;
            }
        }

        [Test]
        public void HapticProfile_ValidatesLengthAmplitudeAndDurationCap()
        {
            var profile = ScriptableObject.CreateInstance<HapticProfile>();
            profile.SetPatternForTesting(new long[] { 20, 30 }, new int[] { 180, 220 });
            Assert.IsTrue(profile.IsValid(out _));

            // Mismatched lengths
            profile.SetPatternForTesting(new long[] { 20, 30 }, new int[] { 180 });
            Assert.IsFalse(profile.IsValid(out _));

            // Amplitude > 255
            profile.SetPatternForTesting(new long[] { 20 }, new int[] { 300 });
            Assert.IsFalse(profile.IsValid(out _));

            // Duration > 400 ms
            profile.SetPatternForTesting(new long[] { 250, 200 }, new int[] { 100, 100 });
            Assert.IsFalse(profile.IsValid(out _));

            Object.DestroyImmediate(profile);
        }
    }
}
