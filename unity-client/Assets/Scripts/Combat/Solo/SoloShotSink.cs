using System;
using LightWars.AR.Providers;
using LightWars.Core;
using Unity.Profiling;
using UnityEngine;

namespace LightWars.Combat.Solo
{
    public sealed class HitTargetMetadata : MonoBehaviour
    {
        public int TargetId;
        public HitZone Zone = HitZone.Body;
        public DroneStateMachine DroneAI;
        public BossWardenController Boss;
        public bool IsFrontalCollider;
    }

    public sealed class DepthAimPointProvider : IAimPointProvider
    {
        private readonly IDepthProvider _depth;
        private readonly LayerMask _droneMask;
        private readonly float _maxRange;

        public DepthAimPointProvider(IDepthProvider depth, LayerMask droneMask, float maxRange = 35f)
        {
            _depth = depth;
            _droneMask = droneMask;
            _maxRange = maxRange;
        }

        public Vector3 GetAimPoint(Ray aimRay)
        {
            float dist = _maxRange;
            if (Physics.Raycast(aimRay, out RaycastHit hit, _maxRange, _droneMask))
            {
                dist = hit.distance;
            }
            if (_depth != null && _depth.IsAvailable)
            {
                float? realDepth = _depth.SampleDepthMeters(new Vector2(0.5f, 0.5f));
                if (realDepth.HasValue && realDepth.Value > 0.1f)
                {
                    dist = Mathf.Min(dist, realDepth.Value);
                }
            }
            return aimRay.origin + aimRay.direction.normalized * dist;
        }
    }

    /// <summary>
    /// Authoritative Solo Mode hit resolver implementing IShotSink.
    /// Calls Physics.SyncTransforms() so kinematic drone colliders moved in Update() are up-to-date
    /// in PhysX before Physics.RaycastNonAlloc executes.
    /// </summary>
    public sealed class SoloShotSink : IShotSink
    {
        public static readonly ProfilerMarker HitResolveMarker = new ProfilerMarker("LightWars.HitResolve");

        private readonly EventBus _bus;
        private readonly IDepthProvider _depth;
        private readonly IImpactSink _impacts;
        private readonly RaycastHit[] _hitBuffer = new RaycastHit[16];
        private readonly LayerMask _droneLayerMask;

        public int ShotsFired { get; private set; }
        public int ShotsHit { get; private set; }

        public SoloShotSink(EventBus bus, IDepthProvider depth, IImpactSink impacts, LayerMask droneLayerMask)
        {
            _bus = bus;
            _depth = depth;
            _impacts = impacts;
            _droneLayerMask = droneLayerMask;
        }

        public static float GetZoneMultiplier(HitZone zone) => zone switch
        {
            HitZone.HeadCore => 1.5f,
            HitZone.WeakPoint => 2.5f,
            _ => 1.0f
        };

        public static bool EvaluateHitAgainstDepth(IDepthProvider depth, float hitDistanceM, float toleranceM = 0.15f)
        {
            return !DepthSampler.IsBlockedByRealGeometry(depth, new Vector2(0.5f, 0.5f), hitDistanceM, toleranceM);
        }

        public void SubmitShot(in ShotFiredEvent shot)
        {
            using (HitResolveMarker.Auto())
            {
                ShotsFired++;
                Physics.SyncTransforms();

                int count = Physics.RaycastNonAlloc(shot.AimRay, _hitBuffer, 40f, _droneLayerMask);
                if (count <= 0) return;

                int closestIdx = -1;
                float minDist = float.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    if (_hitBuffer[i].distance < minDist)
                    {
                        minDist = _hitBuffer[i].distance;
                        closestIdx = i;
                    }
                }
                if (closestIdx < 0) return;

                RaycastHit hit = _hitBuffer[closestIdx];
                if (!EvaluateHitAgainstDepth(_depth, hit.distance))
                {
                    // Shot blocked by nearer real-world geometry
                    return;
                }

                var meta = hit.collider.GetComponent<HitTargetMetadata>();
                if (meta == null) return;

                int dmg = Mathf.RoundToInt(20f * GetZoneMultiplier(meta.Zone));
                bool killed = false;
                if (meta.Boss != null)
                {
                    killed = meta.Boss.ApplyDamage(dmg, meta.Zone == HitZone.WeakPoint, meta.IsFrontalCollider);
                }
                else if (meta.DroneAI != null)
                {
                    killed = meta.DroneAI.ApplyDamage(dmg);
                }

                ShotsHit++;
                _impacts?.SpawnSpark(hit.point, hit.normal, Color.cyan);
                _bus?.Publish(new SoloHitConfirmedEvent(meta.Zone, meta.TargetId, dmg, killed));
                _bus?.Publish(new HitConfirmedEvent(meta.Zone != HitZone.Body));
            }
        }
    }
}
