using System.Collections.Generic;
using LightWars.AR.Providers;
using LightWars.Core;
using NUnit.Framework;
using UnityEngine;

namespace LightWars.Combat.Solo.Tests
{
    public class SpawnPlannerTests
    {
        [Test]
        public void SpawnPlanner_1000SeedPropertyTest_RespectsDistanceHeightAndDepthWall()
        {
            var planes = new List<ARPlaneInfo>
            {
                new ARPlaneInfo(new Vector3(0f, 0f, 2f), Vector3.up, Vector2.one * 3f, PlaneAlignmentKind.HorizontalUp)
            };
            var depth = new FakeDepthProvider { IsAvailable = true, ConstantDepthMeters = 8.0f };
            var rng = new SeededRandom(2026);
            var existing = new List<Vector3>();

            for (int i = 0; i < 1000; i++)
            {
                bool ok = SpawnPlanner.TryPlanSpawn(
                    new Vector3(0f, 1.5f, 0f),
                    Vector3.forward,
                    planes,
                    depth,
                    existing,
                    rng,
                    isBoss: false,
                    out Vector3 pos);

                Assert.IsTrue(ok);
                float horizDist = Vector2.Distance(new Vector2(pos.x, pos.z), Vector2.zero);
                Assert.GreaterOrEqual(horizDist, 2.0f - 1e-3f);
                Assert.LessOrEqual(horizDist, 6.0f + 1e-3f);
                Assert.GreaterOrEqual(Vector3.Distance(new Vector3(0f, 1.5f, 0f), pos), SpawnPlanner.MinCameraDistanceM - 1e-3f);
                Assert.GreaterOrEqual(pos.y, 0.6f - 1e-3f);
                Assert.LessOrEqual(pos.y, 2.0f + 1e-3f);
            }
        }

        [Test]
        public void SpawnPlanner_RejectsCandidatesBehindWall_AndFallsBackWithoutPlanes()
        {
            var wallDepth = new FakeDepthProvider { IsAvailable = true, ConstantDepthMeters = 1.2f };
            var rng = new SeededRandom(42);

            // All front-hemisphere candidates (2-6m) are behind the 1.2m wall, only side/rear succeed
            bool ok = SpawnPlanner.TryPlanSpawn(
                new Vector3(0f, 1.5f, 0f), Vector3.forward, null, wallDepth, null, rng, false, out Vector3 pos);
            Assert.IsTrue(ok);
            Assert.LessOrEqual(Vector3.Dot(Vector3.forward, (pos - new Vector3(0f, 1.5f, 0f)).normalized), 0.2f);
        }
    }
}
