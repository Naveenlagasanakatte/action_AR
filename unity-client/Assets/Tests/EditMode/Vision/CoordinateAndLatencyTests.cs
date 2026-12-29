using LightWars.Core;
using NUnit.Framework;
using UnityEngine;

namespace LightWars.Vision.Tests
{
    public class CoordinateAndLatencyTests
    {
        [Test]
        public void CoordinateMapper_RoundTripsAcrossAll4OrientationsAndMirror()
        {
            var rng = new System.Random(101);
            var orientations = new[]
            {
                ScreenOrientation.LandscapeLeft,
                ScreenOrientation.LandscapeRight,
                ScreenOrientation.Portrait,
                ScreenOrientation.PortraitUpsideDown
            };
            var crop = new RectInt(160, 0, 720, 720);

            foreach (var orient in orientations)
            {
                foreach (bool mirror in new[] { false, true })
                {
                    for (int i = 0; i < 250; i++)
                    {
                        var modelPt = new Vector2((float)rng.NextDouble(), (float)rng.NextDouble());
                        Vector2 vp = CoordinateMapper.ModelToViewport(modelPt, 1040, 720, crop, orient, mirror);
                        Vector2 back = CoordinateMapper.ViewportToModel(vp, 1040, 720, crop, orient, mirror);
                        Assert.AreEqual(modelPt.x, back.x, 1e-4f);
                        Assert.AreEqual(modelPt.y, back.y, 1e-4f);
                    }
                }
            }
        }

        [Test]
        public void LatencyCompensator_RejectsBehindCameraAndShiftsOnYaw()
        {
            var intrinsics = new CameraIntrinsicsData(new Vector2(300f, 300f), new Vector2(160f, 160f), new Vector2Int(320, 320));
            var firePose = new Pose(Vector3.zero, Quaternion.Euler(0f, 5f, 0f));

            bool ok = LatencyCompensator.TryReprojectViewportPoint(
                new Vector2(0.5f, 0.5f), Pose.identity, firePose, intrinsics, 5.0f, Vector2.zero, 0.05f, 0.1f, out Vector2 comp);
            Assert.IsTrue(ok);
            Assert.Less(comp.x, 0.5f); // Camera yawed right (+5 deg), so stationary target shifts left

            // 180 deg turn -> target behind camera -> rejected
            var backPose = new Pose(Vector3.zero, Quaternion.Euler(0f, 180f, 0f));
            Assert.IsFalse(LatencyCompensator.TryReprojectViewportPoint(
                new Vector2(0.5f, 0.5f), Pose.identity, backPose, intrinsics, 5.0f, Vector2.zero, 0.05f, 0.1f, out _));
        }

        [Test]
        public void RangeEstimator_AndTimestampMapper_WorkAsExpected()
        {
            float d = RangeEstimator.EstimateFromBoxHeight(300f, 100f, 1.70f);
            Assert.AreEqual(5.1f, d, 0.001f);
            Assert.AreEqual(2_500_000_000L, TimestampMapper.FromArkitSeconds(2.5));
        }
    }
}
