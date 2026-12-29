using System;
using LightWars.AR.Providers;
using LightWars.Core;
using NUnit.Framework;
using UnityEngine;

namespace LightWars.Vision.Tests
{
    public class HitEvaluatorTests
    {
        private static DetectionSet MakeSet(long tsNs, params PersonDetection[] dets)
        {
            var set = new DetectionSet
            {
                FrameIndex = 1,
                TimestampNs = tsNs,
                CameraPose = Pose.identity,
                Intrinsics = new CameraIntrinsicsData(new Vector2(300f, 300f), new Vector2(160f, 160f), new Vector2Int(320, 320)),
                SourceWidth = 320,
                SourceHeight = 320,
                CropRect = new RectInt(0, 0, 320, 320),
                Orientation = ScreenOrientation.LandscapeLeft,
                IsMirrored = false,
                Count = dets.Length
            };
            for (int i = 0; i < dets.Length; i++) set.Detections[i] = dets[i];
            return set;
        }

        [Test]
        public void Evaluate_StaleBoundary_149_150_151Ms()
        {
            var set = MakeSet(1_000_000_000L, new PersonDetection
            {
                NormalizedModelBox = new Rect(0.4f, 0.25f, 0.2f, 0.5f),
                Score = 0.9f,
                TrackId = 1
            });
            // Person at 3.0m in front of a 6.0m background so flat-poster penalty does not mask staleness.
            var depth = new FakeDepthProvider
            {
                IsAvailable = true,
                ConstantDepthMeters = 6.0f,
                RegionDepthOverrideMeters = 3.0f
            };
            var cfg = HitEvalConfig.Default;

            var r149 = HitEvaluator.Evaluate(set, 1_149_000_000L, Pose.identity, 0f, 30f, depth, VisionAvailabilityState.Active, cfg);
            Assert.IsTrue(r149.Hit);

            var r150 = HitEvaluator.Evaluate(set, 1_150_000_000L, Pose.identity, 0f, 30f, depth, VisionAvailabilityState.Active, cfg);
            Assert.IsTrue(r150.Hit);

            var r151 = HitEvaluator.Evaluate(set, 1_151_000_000L, Pose.identity, 0f, 30f, depth, VisionAvailabilityState.Active, cfg);
            Assert.IsFalse(r151.Hit);
            Assert.AreEqual(MissReason.StaleDetection, r151.MissReason);
        }

        [Test]
        public void Evaluate_WallBlockedAndEdgeTouchingBodyOnly()
        {
            // Edge-touching box (yMin == 0) must never award HeadCore
            var edgeSet = MakeSet(1_000_000_000L, new PersonDetection
            {
                NormalizedModelBox = new Rect(0.4f, 0.0f, 0.2f, 0.6f),
                Score = 0.95f,
                TrackId = 2
            });
            var depth = new FakeDepthProvider { IsAvailable = true, ConstantDepthMeters = 3.0f };
            var cfg = HitEvalConfig.Default;

            var edgeRes = HitEvaluator.Evaluate(edgeSet, 1_010_000_000L, Pose.identity, 0f, 30f, depth, VisionAvailabilityState.Active, cfg);
            Assert.IsTrue(edgeRes.Hit);
            Assert.AreEqual(HitZone.Body, edgeRes.Zone);

            // Wall blocking: person at 4.0m, crosshair wall at 2.0m
            depth.RegionDepthOverrideMeters = 4.0f;
            depth.ConstantDepthMeters = 2.0f;
            var blocked = HitEvaluator.Evaluate(edgeSet, 1_010_000_000L, Pose.identity, 0f, 30f, depth, VisionAvailabilityState.Active, cfg);
            Assert.IsFalse(blocked.Hit);
            Assert.AreEqual(MissReason.BlockedByGeometry, blocked.MissReason);
        }

        [Test]
        public void Evaluate_ZeroManagedAllocationAfterWarmup()
        {
            var set = MakeSet(1_000_000_000L, new PersonDetection
            {
                NormalizedModelBox = new Rect(0.4f, 0.25f, 0.2f, 0.5f),
                Score = 0.9f,
                TrackId = 1
            });
            var depth = new FakeDepthProvider { IsAvailable = true, ConstantDepthMeters = 3.0f };
            var cfg = HitEvalConfig.Default;

            HitEvaluator.Evaluate(set, 1_010_000_000L, Pose.identity, 0f, 30f, depth, VisionAvailabilityState.Active, cfg);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                HitEvaluator.Evaluate(set, 1_010_000_000L, Pose.identity, 0f, 30f, depth, VisionAvailabilityState.Active, cfg);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(0, after - before);
        }
    }
}
