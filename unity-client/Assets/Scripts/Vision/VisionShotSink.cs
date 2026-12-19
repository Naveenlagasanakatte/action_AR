using LightWars.Core;
using Unity.Profiling;
using UnityEngine;

namespace LightWars.Vision
{
    /// <summary>
    /// Fire-time Vision hit resolver implementing IShotSink and IHitResolver in <= 0.5 ms
    /// with zero managed allocations.
    /// </summary>
    public sealed class VisionShotSink : IShotSink, IHitResolver
    {
        public static readonly ProfilerMarker ResolveMarker = new ProfilerMarker("LightWars.Vision.Resolve");

        private readonly IPersonDetector _detector;
        private readonly IDepthProvider _depth;
        private readonly EventBus _bus;
        private readonly DetectionSet _scratchSet = new DetectionSet();

        public VisionAvailabilityState Availability { get; set; } = VisionAvailabilityState.Active;
        public float CurrentSpreadDeg { get; set; }
        public float WeaponMaxRangeM { get; set; } = 35f;
        public bool PublishPredictedHitConfirmed { get; set; } = true;
        public HitEvalConfig Config { get; set; } = HitEvalConfig.Default;

        public VisionShotSink(IPersonDetector detector, IDepthProvider depth, EventBus bus)
        {
            _detector = detector;
            _depth = depth;
            _bus = bus;
        }

        public void SubmitShot(in ShotFiredEvent shot)
        {
            HitResult res = ResolveAtFire(in shot);
            _bus?.Publish(new VisionHitResolvedEvent(in res));
            if (res.Hit && PublishPredictedHitConfirmed)
            {
                _bus?.Publish(new HitConfirmedEvent(res.Zone == HitZone.HeadCore));
            }
        }

        public HitResult ResolveAtFire(in ShotFiredEvent shot)
        {
            using (ResolveMarker.Auto())
            {
                long nowNs = TimestampMapper.MonotonicNowNs();
                if (_detector == null || !_detector.TryGetLatest(_scratchSet))
                {
                    return new HitResult
                    {
                        TimestampNs = nowNs,
                        MissReason = Availability == VisionAvailabilityState.Unavailable
                            ? MissReason.Unavailable
                            : MissReason.NoDetection
                    };
                }

                var firePose = new Pose(shot.AimRay.origin, Quaternion.LookRotation(shot.AimRay.direction));
                return HitEvaluator.Evaluate(
                    _scratchSet, nowNs, firePose, CurrentSpreadDeg, WeaponMaxRangeM, _depth, Availability, Config);
            }
        }
    }
}
