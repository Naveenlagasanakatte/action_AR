using System.Collections.Generic;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Combat.Solo
{
    /// <summary>
    /// Pure-C# spatial spawn planner enforcing real-meter bounds, frustum distribution,
    /// min separation, depth wall rejection, and 5s no-plane fallback.
    /// </summary>
    public static class SpawnPlanner
    {
        public const float DefaultFloorOffsetBelowCameraM = 1.4f;
        public const float NoPlaneHintTimeoutSec = 5.0f;
        public const float MinCameraDistanceM = 1.5f;
        public const float MinSeparationM = 1.0f;
        public const float DespawnDriftDistanceM = 10.0f;

        public static int GetMaxAliveForTier(QualityTier tier) => tier switch
        {
            QualityTier.Low => 3,
            QualityTier.Med => 5,
            _ => 8
        };

        public static float EstimateFloorY(Vector3 cameraPos, IReadOnlyList<ARPlaneInfo> planes)
        {
            float lowestY = float.MaxValue;
            bool found = false;
            if (planes != null)
            {
                for (int i = 0; i < planes.Count; i++)
                {
                    if (planes[i].Alignment != PlaneAlignmentKind.HorizontalUp) continue;
                    if (Vector3.Distance(cameraPos, planes[i].Center) <= 3.0f && planes[i].Center.y < lowestY)
                    {
                        lowestY = planes[i].Center.y;
                        found = true;
                    }
                }
            }
            return found ? lowestY : cameraPos.y - DefaultFloorOffsetBelowCameraM;
        }

        public static bool TryPlanSpawn(
            Vector3 cameraPos,
            Vector3 cameraForward,
            IReadOnlyList<ARPlaneInfo> planes,
            IDepthProvider depthProvider,
            IReadOnlyList<Vector3> existingDronePositions,
            IRandom rng,
            bool isBoss,
            out Vector3 spawnPos,
            int maxAttempts = 24)
        {
            float floorY = EstimateFloorY(cameraPos, planes);
            float minDist = isBoss ? 4.0f : 2.0f;
            float maxDist = 6.0f;

            Vector3 flatFwd = new Vector3(cameraForward.x, 0f, cameraForward.z);
            if (flatFwd.sqrMagnitude < 1e-4f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                // >= 70% inside frustum (+-50 deg), remaining to sides/behind
                bool insideFrustum = rng.Range(0f, 1f) < 0.75f;
                float yawDeg = insideFrustum ? rng.Range(-48f, 48f) : rng.Range(55f, 305f);
                Vector3 dir = Quaternion.Euler(0f, yawDeg, 0f) * flatFwd;
                float horizDist = rng.Range(minDist, maxDist);
                float heightAboveFloor = rng.Range(0.6f, 2.0f);

                Vector3 candidate = new Vector3(
                    cameraPos.x + dir.x * horizDist,
                    floorY + heightAboveFloor,
                    cameraPos.z + dir.z * horizDist);

                float camDist = Vector3.Distance(cameraPos, candidate);
                if (camDist < MinCameraDistanceM) continue;

                // Separation check
                bool tooClose = false;
                if (existingDronePositions != null)
                {
                    for (int i = 0; i < existingDronePositions.Count; i++)
                    {
                        if (Vector3.Distance(candidate, existingDronePositions[i]) < MinSeparationM)
                        {
                            tooClose = true;
                            break;
                        }
                    }
                }
                if (tooClose) continue;

                // Depth wall rejection for front-hemisphere candidates
                if (depthProvider != null && depthProvider.IsAvailable && Vector3.Dot(cameraForward, (candidate - cameraPos).normalized) > 0.2f)
                {
                    float? sampledDepth = depthProvider.SampleDepthMeters(new Vector2(0.5f, 0.5f));
                    if (sampledDepth.HasValue && sampledDepth.Value > 0.1f && camDist >= (sampledDepth.Value - 0.15f))
                    {
                        continue;
                    }
                }

                spawnPos = candidate;
                return true;
            }

            spawnPos = default;
            return false;
        }
    }
}
