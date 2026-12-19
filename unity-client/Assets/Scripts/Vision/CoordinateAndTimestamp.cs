using System;
using System.Diagnostics;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Vision
{
    /// <summary>
    /// Exact bidirectional mapping between Model Space (0,0 top-left [0..1])
    /// and Unity Viewport Space (0,0 bottom-left [0..1]), accounting for center-crop,
    /// 4 display orientations, and mirroring.
    /// </summary>
    public static class CoordinateMapper
    {
        public static Vector2 ModelToViewport(
            Vector2 modelPt,
            int sourceWidth,
            int sourceHeight,
            RectInt cropRect,
            ScreenOrientation orientation,
            bool isMirrored)
        {
            float mx = Mathf.Clamp01(modelPt.x);
            float my = Mathf.Clamp01(modelPt.y);

            if (isMirrored) my = 1f - my;

            // Map from normalized crop square to normalized sensor space (top-left origin)
            float sx = sourceWidth > 0 ? (cropRect.x + mx * cropRect.width) / sourceWidth : mx;
            float sy = sourceHeight > 0 ? (cropRect.y + my * cropRect.height) / sourceHeight : my;

            // Rotate according to display orientation
            Vector2 oriented = orientation switch
            {
                ScreenOrientation.LandscapeRight => new Vector2(1f - sx, 1f - sy),
                ScreenOrientation.Portrait => new Vector2(1f - sy, sx),
                ScreenOrientation.PortraitUpsideDown => new Vector2(sy, 1f - sx),
                _ => new Vector2(sx, sy) // LandscapeLeft
            };

            // Convert top-left image Y to bottom-left Unity viewport Y
            return new Vector2(oriented.x, 1f - oriented.y);
        }

        public static Vector2 ViewportToModel(
            Vector2 viewportPt,
            int sourceWidth,
            int sourceHeight,
            RectInt cropRect,
            ScreenOrientation orientation,
            bool isMirrored)
        {
            // Bottom-left viewport Y -> top-left oriented Y
            Vector2 oriented = new Vector2(Mathf.Clamp01(viewportPt.x), 1f - Mathf.Clamp01(viewportPt.y));

            Vector2 sensor = orientation switch
            {
                ScreenOrientation.LandscapeRight => new Vector2(1f - oriented.x, 1f - oriented.y),
                ScreenOrientation.Portrait => new Vector2(oriented.y, 1f - oriented.x),
                ScreenOrientation.PortraitUpsideDown => new Vector2(1f - oriented.y, oriented.x),
                _ => oriented
            };

            float mx = cropRect.width > 0 && sourceWidth > 0
                ? (sensor.x * sourceWidth - cropRect.x) / cropRect.width
                : sensor.x;
            float my = cropRect.height > 0 && sourceHeight > 0
                ? (sensor.y * sourceHeight - cropRect.y) / cropRect.height
                : sensor.y;

            if (isMirrored) my = 1f - my;
            return new Vector2(mx, my);
        }

        public static Ray ModelToCameraRay(
            Vector2 modelPt,
            CameraIntrinsicsData intrinsics,
            Pose cameraPose,
            int modelInputSize)
        {
            float px = modelPt.x * modelInputSize;
            float py = modelPt.y * modelInputSize;
            float scaleX = intrinsics.ResolutionPx.x > 0 ? (float)modelInputSize / intrinsics.ResolutionPx.x : 1f;
            float scaleY = intrinsics.ResolutionPx.y > 0 ? (float)modelInputSize / intrinsics.ResolutionPx.y : 1f;

            float fx = Mathf.Max(1f, intrinsics.FocalLengthPx.x * scaleX);
            float fy = Mathf.Max(1f, intrinsics.FocalLengthPx.y * scaleY);
            float cx = intrinsics.PrincipalPointPx.x > 0 ? intrinsics.PrincipalPointPx.x * scaleX : modelInputSize * 0.5f;
            float cy = intrinsics.PrincipalPointPx.y > 0 ? intrinsics.PrincipalPointPx.y * scaleY : modelInputSize * 0.5f;

            Vector3 localDir = new Vector3((px - cx) / fx, -(py - cy) / fy, 1f).normalized;
            return new Ray(cameraPose.position, cameraPose.rotation * localDir);
        }
    }

    /// <summary>
    /// Normalizes ARCore (ns boot time) and ARKit (seconds) timestamps to one monotonic client clock in ns.
    /// Never uses wall-clock time.
    /// </summary>
    public static class TimestampMapper
    {
        public static long MonotonicNowNs()
        {
            return (long)((Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency) * 1_000_000_000.0);
        }

        public static long FromArcoreNanoseconds(long arcoreTimestampNs) => arcoreTimestampNs;

        public static long FromArkitSeconds(double arkitTimestampSeconds) =>
            (long)(arkitTimestampSeconds * 1_000_000_000.0);
    }
}
