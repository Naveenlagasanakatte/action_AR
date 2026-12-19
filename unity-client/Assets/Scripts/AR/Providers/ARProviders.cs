using System.Collections.Generic;
using LightWars.Core;
using Unity.Collections;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace LightWars.AR.Providers
{
    public sealed class ARPlaneProvider : IPlaneProvider
    {
        private readonly ARPlaneManager _manager;
        public ARPlaneProvider(ARPlaneManager manager) { _manager = manager; }

        public void GetPlanes(List<ARPlaneInfo> results)
        {
            results.Clear();
            if (_manager == null) return;

            foreach (ARPlane plane in _manager.trackables)
            {
                if (plane.trackingState != TrackingState.Tracking) continue;
                PlaneAlignmentKind kind = plane.alignment switch
                {
                    PlaneAlignment.HorizontalDown => PlaneAlignmentKind.HorizontalDown,
                    PlaneAlignment.Vertical => PlaneAlignmentKind.Vertical,
                    _ => PlaneAlignmentKind.HorizontalUp
                };
                results.Add(new ARPlaneInfo(plane.center, plane.normal, plane.size * 0.5f, kind));
            }
        }
    }

    public sealed class FakePlaneProvider : IPlaneProvider
    {
        public readonly List<ARPlaneInfo> Planes = new List<ARPlaneInfo>();
        public void GetPlanes(List<ARPlaneInfo> results)
        {
            results.Clear();
            results.AddRange(Planes);
        }
    }

    /// <summary>
    /// Standalone depth-occlusion helper reused by SoloShotSink (Phase 4) and Vision hit pipeline (Phase 5).
    /// </summary>
    public static class DepthSampler
    {
        public const float DefaultOcclusionToleranceMeters = 0.15f;

        /// <summary>
        /// Returns true if a real-world surface is nearer than the virtual target distance minus tolerance.
        /// </summary>
        public static bool IsBlockedByRealGeometry(
            IDepthProvider depthProvider,
            Vector2 viewportPoint,
            float targetDistanceMeters,
            float toleranceMeters = DefaultOcclusionToleranceMeters)
        {
            if (depthProvider == null || !depthProvider.IsAvailable) return false;
            float? realDepth = depthProvider.SampleDepthMeters(viewportPoint);
            if (!realDepth.HasValue || realDepth.Value <= 0.01f) return false;
            return realDepth.Value < (targetDistanceMeters - toleranceMeters);
        }
    }

    public sealed class ARDepthProvider : IDepthProvider
    {
        public static readonly ProfilerMarker DepthSampleMarker = new ProfilerMarker("LightWars.Depth.Sample");

        private readonly AROcclusionManager _occlusion;
        private float[] _cachedMeters;
        private int _width;
        private int _height;
        private double _lastAcquireSec = -1.0;

        public ARDepthProvider(AROcclusionManager occlusion) { _occlusion = occlusion; }

        public bool IsAvailable =>
            _occlusion != null &&
            _occlusion.descriptor != null &&
            _occlusion.descriptor.environmentDepthImageSupported == Supported.Supported;

        /// <summary>Amortized CPU depth refresh (at most 15 Hz) with strict XRCpuImage disposal.</summary>
        public void RefreshAmortized(double nowSeconds)
        {
            if (!IsAvailable || (nowSeconds - _lastAcquireSec) < (1.0 / 15.0)) return;
            _lastAcquireSec = nowSeconds;

            using (DepthSampleMarker.Auto())
            {
                if (!_occlusion.TryAcquireEnvironmentDepthCpuImage(out XRCpuImage cpuImage)) return;
                try
                {
                    if (!cpuImage.valid) return;
                    XRCpuImage.Plane plane = cpuImage.GetPlane(0);
                    int count = cpuImage.width * cpuImage.height;
                    if (_cachedMeters == null || _cachedMeters.Length != count)
                    {
                        _cachedMeters = new float[count];
                    }
                    _width = cpuImage.width;
                    _height = cpuImage.height;

                    NativeArray<byte> raw = plane.data;
                    if (cpuImage.format == XRCpuImage.Format.DepthFloat32 && raw.Length >= count * 4)
                    {
                        var floats = raw.Reinterpret<float>(1);
                        for (int i = 0; i < count; i++) _cachedMeters[i] = floats[i];
                    }
                    else if (cpuImage.format == XRCpuImage.Format.DepthUint16 && raw.Length >= count * 2)
                    {
                        var shorts = raw.Reinterpret<ushort>(1);
                        for (int i = 0; i < count; i++) _cachedMeters[i] = shorts[i] * 0.001f;
                    }
                }
                finally
                {
                    cpuImage.Dispose();
                }
            }
        }

        public float? SampleDepthMeters(Vector2 viewportPoint)
        {
            using (DepthSampleMarker.Auto())
            {
                if (_cachedMeters == null || _width <= 0 || _height <= 0) return null;
                int x = Mathf.Clamp(Mathf.RoundToInt(viewportPoint.x * (_width - 1)), 0, _width - 1);
                int y = Mathf.Clamp(Mathf.RoundToInt(viewportPoint.y * (_height - 1)), 0, _height - 1);
                float d = _cachedMeters[y * _width + x];
                return d > 0.01f ? d : (float?)null;
            }
        }

        private readonly float[] _regionScratch = new float[25];

        public float? SampleRegionMedian(Rect viewportRect)
        {
            using (DepthSampleMarker.Auto())
            {
                if (_cachedMeters == null || _width <= 0 || _height <= 0) return null;
                int validCount = 0;
                for (int gy = 0; gy < 5; gy++)
                {
                    float vy = Mathf.Lerp(viewportRect.yMin, viewportRect.yMax, gy / 4f);
                    int y = Mathf.Clamp(Mathf.RoundToInt(vy * (_height - 1)), 0, _height - 1);
                    for (int gx = 0; gx < 5; gx++)
                    {
                        float vx = Mathf.Lerp(viewportRect.xMin, viewportRect.xMax, gx / 4f);
                        int x = Mathf.Clamp(Mathf.RoundToInt(vx * (_width - 1)), 0, _width - 1);
                        float d = _cachedMeters[y * _width + x];
                        if (d > 0.01f) _regionScratch[validCount++] = d;
                    }
                }
                if (validCount == 0) return null;
                System.Array.Sort(_regionScratch, 0, validCount);
                return _regionScratch[validCount / 2];
            }
        }
    }

    public sealed class FakeDepthProvider : IDepthProvider
    {
        public bool IsAvailable { get; set; }
        public float? ConstantDepthMeters { get; set; }
        public float? RegionDepthOverrideMeters { get; set; }

        public float? SampleDepthMeters(Vector2 viewportPoint) => IsAvailable ? ConstantDepthMeters : null;
        public float? SampleRegionMedian(Rect viewportRect) =>
            IsAvailable ? (RegionDepthOverrideMeters ?? ConstantDepthMeters) : null;
    }

    public sealed class ARAnchorProvider : IAnchorProvider
    {
        private Pose _targetPose = Pose.identity;
        private Pose _smoothedPose = Pose.identity;
        private bool _hasAnchor;

        public bool IsTracking => ARSession.state == ARSessionState.SessionTracking;

        public void CreateOrResetArenaAnchor(Pose worldPose)
        {
            _targetPose = worldPose;
            _smoothedPose = worldPose;
            _hasAnchor = true;
        }

        public void UpdateAnchorPose(Pose rawAnchorPose, float dt)
        {
            if (!_hasAnchor) return;
            _targetPose = rawAnchorPose;
            float t = 1f - Mathf.Exp(-8f * Mathf.Max(0f, dt));
            _smoothedPose = new Pose(
                Vector3.Lerp(_smoothedPose.position, _targetPose.position, t),
                Quaternion.Slerp(_smoothedPose.rotation, _targetPose.rotation, t));
        }

        public Pose GetSmoothedAnchorPose() => _smoothedPose;
    }

    public sealed class FakeAnchorProvider : IAnchorProvider
    {
        public bool IsTracking { get; set; } = true;
        private Pose _pose = Pose.identity;
        public Pose GetSmoothedAnchorPose() => _pose;
        public void CreateOrResetArenaAnchor(Pose worldPose) => _pose = worldPose;
    }
}
