using System.Collections.Generic;
using UnityEngine;

namespace LightWars.Core
{
    public enum HitZone
    {
        Body = 0,
        HeadCore = 1,
        WeakPoint = 2
    }

    public enum DifficultyPreset
    {
        Easy = 0,
        Normal = 1,
        Hard = 2
    }

    public enum PlaneAlignmentKind
    {
        HorizontalUp = 0,
        HorizontalDown = 1,
        Vertical = 2
    }

    public readonly struct ARPlaneInfo
    {
        public readonly Vector3 Center;
        public readonly Vector3 Normal;
        public readonly Vector2 Extents;
        public readonly PlaneAlignmentKind Alignment;

        public ARPlaneInfo(Vector3 center, Vector3 normal, Vector2 extents, PlaneAlignmentKind alignment)
        {
            Center = center;
            Normal = normal;
            Extents = extents;
            Alignment = alignment;
        }
    }

    public interface IPlaneProvider
    {
        void GetPlanes(List<ARPlaneInfo> results);
    }

    public interface IDepthProvider
    {
        bool IsAvailable { get; }
        /// <summary>Returns sampled real-world depth in meters at normalized viewport [0..1]x[0..1], or null if unavailable.</summary>
        float? SampleDepthMeters(Vector2 viewportPoint);
        /// <summary>Returns median valid depth in meters over a normalized viewport rectangle, or null if unavailable.</summary>
        float? SampleRegionMedian(Rect viewportRect);
    }

    public interface IAnchorProvider
    {
        bool IsTracking { get; }
        Pose GetSmoothedAnchorPose();
        void CreateOrResetArenaAnchor(Pose worldPose);
    }

    public interface IRandom
    {
        float Range(float minInclusive, float maxInclusive);
        int RangeInt(int minInclusive, int maxExclusive);
    }

    public sealed class SeededRandom : IRandom
    {
        private readonly System.Random _rng;
        public SeededRandom(int seed) { _rng = new System.Random(seed); }

        public float Range(float minInclusive, float maxInclusive)
        {
            return minInclusive + (float)_rng.NextDouble() * (maxInclusive - minInclusive);
        }

        public int RangeInt(int minInclusive, int maxExclusive)
        {
            return maxExclusive <= minInclusive ? minInclusive : _rng.Next(minInclusive, maxExclusive);
        }
    }

    public interface ILineOfSight
    {
        bool HasClearLineOfSight(Vector3 fromWorld, Vector3 toWorld);
    }
}
