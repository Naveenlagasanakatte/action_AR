using LightWars.Core;
using UnityEngine;

namespace LightWars.Vision
{
    public static class LatencyCompensator
    {
        public static bool TryReprojectViewportPoint(
            Vector2 detectionViewportPt,
            Pose detectionCameraPose,
            Pose fireCameraPose,
            CameraIntrinsicsData intrinsics,
            float? knownDepthMeters,
            Vector2 trackedVelocityPerSec,
            float ageSec,
            float maxExtrapolationSec,
            out Vector2 compensatedViewportPt)
        {
            float extSec = Mathf.Clamp(ageSec, 0f, Mathf.Max(0f, maxExtrapolationSec));
            Vector2 extrapPt = detectionViewportPt + trackedVelocityPerSec * extSec;

            float fx = Mathf.Max(1f, intrinsics.FocalLengthPx.x);
            float fy = Mathf.Max(1f, intrinsics.FocalLengthPx.y);
            float w = Mathf.Max(1f, intrinsics.ResolutionPx.x);
            float h = Mathf.Max(1f, intrinsics.ResolutionPx.y);
            float cx = intrinsics.PrincipalPointPx.x > 0 ? intrinsics.PrincipalPointPx.x : w * 0.5f;
            float cy = intrinsics.PrincipalPointPx.y > 0 ? intrinsics.PrincipalPointPx.y : h * 0.5f;

            // Viewport [0..1] (bottom-left) -> camera local ray
            float px = extrapPt.x * w;
            float py = (1f - extrapPt.y) * h;
            Vector3 localDir = new Vector3((px - cx) / fx, -(py - cy) / fy, 1f).normalized;

            float range = knownDepthMeters.HasValue && knownDepthMeters.Value > 0.1f ? knownDepthMeters.Value : 100f;
            Vector3 worldPt = detectionCameraPose.position + (detectionCameraPose.rotation * localDir) * range;

            // Reproject into fire-time camera space
            Vector3 fireLocal = Quaternion.Inverse(fireCameraPose.rotation) * (worldPt - fireCameraPose.position);
            if (fireLocal.z <= 0.05f)
            {
                compensatedViewportPt = default;
                return false;
            }

            float u = ((fireLocal.x / fireLocal.z) * fx + cx) / w;
            float vTopLeft = (-(fireLocal.y / fireLocal.z) * fy + cy) / h;
            compensatedViewportPt = new Vector2(u, 1f - vTopLeft);
            return true;
        }
    }

    public static class RangeEstimator
    {
        public static float EstimateFromBoxHeight(float fyPx, float boxHeightPx, float assumedHeightM = 1.70f)
        {
            if (boxHeightPx <= 1f || fyPx <= 1f) return 999f;
            return (fyPx * assumedHeightM) / boxHeightPx;
        }

        public static float EstimateFromShoulders(float fxPx, float shoulderWidthPx, float assumedShoulderM = 0.40f)
        {
            if (shoulderWidthPx <= 1f || fxPx <= 1f) return 999f;
            return (fxPx * assumedShoulderM) / shoulderWidthPx;
        }
    }
}
