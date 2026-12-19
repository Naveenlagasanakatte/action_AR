using System;
using UnityEngine;

namespace LightWars.Core
{
    public enum MissReason
    {
        None = 0,
        NoDetection = 1,
        StaleDetection = 2,
        OutOfRange = 3,
        BlockedByGeometry = 4,
        LowConfidence = 5,
        Unavailable = 6
    }

    public enum DepthSourceKind
    {
        None = 0,
        Depth = 1,
        SizeEstimate = 2
    }

    public enum VisionAvailabilityState
    {
        Unavailable = 0,
        Degraded = 1,
        Active = 2
    }

    public enum DetectorState
    {
        Uninitialized = 0,
        WarmingUp = 1,
        Ready = 2,
        Faulted = 3,
        Unavailable = 4
    }

    public readonly struct CameraIntrinsicsData
    {
        public readonly Vector2 FocalLengthPx;
        public readonly Vector2 PrincipalPointPx;
        public readonly Vector2Int ResolutionPx;

        public CameraIntrinsicsData(Vector2 focalLengthPx, Vector2 principalPointPx, Vector2Int resolutionPx)
        {
            FocalLengthPx = focalLengthPx;
            PrincipalPointPx = principalPointPx;
            ResolutionPx = resolutionPx;
        }
    }

    /// <summary>
    /// Blittable fire-time hit resolution output. Maps to Phase 8 ShotClaim fields.
    /// </summary>
    public struct HitResult
    {
        public bool Hit;
        public HitZone Zone;
        public float Distance;
        public float Confidence;
        public long TimestampNs;
        public MissReason MissReason;
        public int LocalTrackId;
        public float DetectionAgeMs;
        public long FrameIndex;
        public DepthSourceKind DepthSource;
        public bool UsedKeypoints;
    }

    public struct Keypoint2D
    {
        public float X;
        public float Y;
        public float Confidence;
    }

    public struct PersonDetection
    {
        public const int MaxKeypoints = 17;

        public Rect NormalizedModelBox; // Top-left [0..1] model space
        public float Score;
        public bool HasKeypoints;
        public Keypoint2D[] Keypoints; // Preallocated 17-element array
        public Rect TorsoQuadNorm;     // For Phase 9 ring-buffer color sampling
        public int TrackId;
        public Vector2 VelocityPerSec;
    }

    public sealed class DetectionSet
    {
        public const int MaxDetections = 10;

        public long FrameIndex;
        public long TimestampNs;
        public Pose CameraPose;
        public CameraIntrinsicsData Intrinsics;
        public int SourceWidth;
        public int SourceHeight;
        public RectInt CropRect;
        public ScreenOrientation Orientation;
        public bool IsMirrored;
        public int Count;
        public readonly PersonDetection[] Detections = new PersonDetection[MaxDetections];

        public DetectionSet()
        {
            for (int i = 0; i < MaxDetections; i++)
            {
                Detections[i].Keypoints = new Keypoint2D[PersonDetection.MaxKeypoints];
            }
        }
    }

    public struct DetectorStats
    {
        public long FramesSubmitted;
        public long FramesDroppedBusy;
        public long InferenceCount;
        public float MedianWarmupMs;
        public string ActiveBackend;
    }

    public interface IPersonDetector : IDisposable
    {
        DetectorState State { get; }
        DetectorStats Stats { get; }
        void Initialize();
        bool TrySubmit(
            long frameIndex,
            long timestampNs,
            Pose cameraPose,
            CameraIntrinsicsData intrinsics,
            byte[] rgb24,
            int width,
            int height,
            int sourceWidth,
            int sourceHeight,
            RectInt cropRect,
            ScreenOrientation orientation,
            bool isMirrored);
        bool TryGetLatest(DetectionSet target);
    }

    public interface IVisionRateControl
    {
        void SetRateHz(float hz);
        void SetBudgetMsPerFrame(float budgetMs);
    }

    public interface IHitResolver
    {
        HitResult ResolveAtFire(in ShotFiredEvent shot);
    }

    public interface ITargetAttributor
    {
        /// <summary>Returns attributed playerId or "Unknown" when unattributed (no PvP credit).</summary>
        string ResolveTargetId(in HitResult hitResult);
    }

    public sealed class DefaultUnknownTargetAttributor : ITargetAttributor
    {
        public const string UnknownPlayerId = "Unknown";
        public string ResolveTargetId(in HitResult hitResult) => UnknownPlayerId;
    }

    public readonly struct VisionHitResolvedEvent
    {
        public readonly HitResult Result;
        public VisionHitResolvedEvent(in HitResult result) { Result = result; }
    }

    public readonly struct VisionAvailabilityChangedEvent
    {
        public readonly VisionAvailabilityState Availability;
        public VisionAvailabilityChangedEvent(VisionAvailabilityState availability) { Availability = availability; }
    }
}
