using LightWars.Core;
using UnityEngine;

namespace LightWars.Vision
{
    public struct HitEvalConfig
    {
        public float MaxDetectionAgeMs;
        public float MaxExtrapolationMs;
        public float ForgivenessDeg;
        public float MinRangeM;
        public float MaxEffectiveRangeM;
        public float DepthReliableMaxM;
        public float MinHitConfidence;
        public float AssumedPersonHeightM;

        public static HitEvalConfig Default => new HitEvalConfig
        {
            MaxDetectionAgeMs = 150f,
            MaxExtrapolationMs = 100f,
            ForgivenessDeg = 1.5f,
            MinRangeM = 0.8f,
            MaxEffectiveRangeM = 15.0f,
            DepthReliableMaxM = 5.0f,
            MinHitConfidence = 0.50f,
            AssumedPersonHeightM = 1.70f
        };
    }

    /// <summary>
    /// Deterministic, zero-allocation fire-time hit evaluator.
    /// </summary>
    public static class HitEvaluator
    {
        public static HitResult Evaluate(
            DetectionSet detections,
            long fireTimestampNs,
            Pose fireCameraPose,
            float currentSpreadDeg,
            float weaponMaxRangeM,
            IDepthProvider depthProvider,
            VisionAvailabilityState availability,
            in HitEvalConfig cfg)
        {
            var result = new HitResult { TimestampNs = fireTimestampNs };

            if (availability == VisionAvailabilityState.Unavailable)
            {
                result.MissReason = MissReason.Unavailable;
                return result;
            }

            if (detections == null || detections.Count == 0)
            {
                result.MissReason = MissReason.NoDetection;
                return result;
            }

            float ageMs = (float)((fireTimestampNs - detections.TimestampNs) / 1_000_000.0);
            result.DetectionAgeMs = ageMs;
            result.FrameIndex = detections.FrameIndex;

            if (ageMs > cfg.MaxDetectionAgeMs)
            {
                result.MissReason = MissReason.StaleDetection;
                return result;
            }

            float effectiveDeg = cfg.ForgivenessDeg + 0.5f * Mathf.Max(0f, currentSpreadDeg);
            float aimRadiusNorm = Mathf.Tan(effectiveDeg * Mathf.Deg2Rad) * 0.75f;
            Vector2 reticle = new Vector2(0.5f, 0.5f);
            float maxRange = Mathf.Min(cfg.MaxEffectiveRangeM, weaponMaxRangeM);

            int bestIndex = -1;
            float bestDist = float.MaxValue;
            float bestScore = -1f;
            HitZone bestZone = HitZone.Body;
            DepthSourceKind bestDepthSource = DepthSourceKind.None;
            float bestConfidence = 0f;
            bool bestUsedKeypoints = false;

            bool anyBlockedByWall = false;
            bool anyOutOfRange = false;
            bool anyLowConfidence = false;

            for (int i = 0; i < detections.Count; i++)
            {
                PersonDetection det = detections.Detections[i];
                Rect box = det.NormalizedModelBox;

                // Map model center to viewport
                Vector2 centerVp = CoordinateMapper.ModelToViewport(
                    box.center, detections.SourceWidth, detections.SourceHeight,
                    detections.CropRect, detections.Orientation, detections.IsMirrored);

                // Size-based distance estimate
                float fy = detections.Intrinsics.FocalLengthPx.y > 0 ? detections.Intrinsics.FocalLengthPx.y : 300f;
                float boxPx = Mathf.Max(1f, box.height * Mathf.Max(1, detections.Intrinsics.ResolutionPx.y));
                float sizeDist = RangeEstimator.EstimateFromBoxHeight(fy, boxPx, cfg.AssumedPersonHeightM);

                // Depth sampling
                Rect vpRect = new Rect(centerVp.x - box.width * 0.25f, centerVp.y - box.height * 0.25f, box.width * 0.5f, box.height * 0.5f);
                float? sampledDepth = depthProvider != null && depthProvider.IsAvailable
                    ? depthProvider.SampleRegionMedian(vpRect)
                    : null;

                float personDist;
                DepthSourceKind depthSrc;
                float depthConsistency = 1.0f;
                float sizeConsistency = 1.0f;

                if (sampledDepth.HasValue && sampledDepth.Value <= cfg.DepthReliableMaxM)
                {
                    personDist = sampledDepth.Value;
                    depthSrc = DepthSourceKind.Depth;
                    float relDiff = Mathf.Abs(personDist - sizeDist) / Mathf.Max(0.1f, personDist);
                    if (relDiff > 0.35f) sizeConsistency = 0.65f;
                }
                else
                {
                    personDist = sizeDist;
                    depthSrc = DepthSourceKind.SizeEstimate;
                    if (depthProvider == null || !depthProvider.IsAvailable)
                    {
                        depthSrc = DepthSourceKind.None;
                        depthConsistency = 0.80f;
                    }
                    else
                    {
                        depthConsistency = 0.88f; // > 5m depth reliability penalty
                    }
                }

                // Latency compensation
                if (!LatencyCompensator.TryReprojectViewportPoint(
                        centerVp, detections.CameraPose, fireCameraPose, detections.Intrinsics,
                        personDist, det.VelocityPerSec, ageMs * 0.001f, cfg.MaxExtrapolationMs * 0.001f,
                        out Vector2 compCenter))
                {
                    continue;
                }

                // Zone geometry intersection
                Rect compBox = new Rect(compCenter.x - box.width * 0.5f, compCenter.y - box.height * 0.5f, box.width, box.height);
                if (!IntersectsCircle(compBox, reticle, aimRadiusNorm)) continue;

                if (personDist < cfg.MinRangeM || personDist > maxRange)
                {
                    anyOutOfRange = true;
                    continue;
                }

                // Wall occlusion check at crosshair
                float? crosshairDepth = depthProvider != null && depthProvider.IsAvailable
                    ? depthProvider.SampleDepthMeters(reticle)
                    : null;
                float wallTol = Mathf.Max(0.25f, 0.08f * personDist);
                if (crosshairDepth.HasValue && crosshairDepth.Value + wallTol < personDist)
                {
                    anyBlockedByWall = true;
                    continue;
                }

                // Head vs Body zone
                bool touchesEdge = box.xMin <= 0.01f || box.xMax >= 0.99f || box.yMin <= 0.01f || box.yMax >= 0.99f;
                HitZone zone = HitZone.Body;
                float keypointFactor = 1.0f;

                if (!touchesEdge)
                {
                    if (det.HasKeypoints && det.Keypoints != null && det.Keypoints[0].Confidence >= 0.5f)
                    {
                        Vector2 headVp = CoordinateMapper.ModelToViewport(
                            new Vector2(det.Keypoints[0].X, det.Keypoints[0].Y),
                            detections.SourceWidth, detections.SourceHeight,
                            detections.CropRect, detections.Orientation, detections.IsMirrored);
                        if (Vector2.Distance(headVp, reticle) <= (box.height * 0.14f + aimRadiusNorm))
                        {
                            zone = HitZone.HeadCore;
                        }
                    }
                    else
                    {
                        // Top 15% height, central 40% width (Unity viewport top = yMax)
                        Rect headRect = new Rect(
                            compBox.x + compBox.width * 0.30f,
                            compBox.yMax - compBox.height * 0.15f,
                            compBox.width * 0.40f,
                            compBox.height * 0.15f);
                        if (det.Score >= 0.6f && IntersectsCircle(headRect, reticle, aimRadiusNorm))
                        {
                            zone = HitZone.HeadCore;
                        }
                    }
                }

                // Flat-surface penalty (box depth matches surrounding ring within 0.1 m)
                float flatPenalty = 1.0f;
                if (sampledDepth.HasValue && crosshairDepth.HasValue && Mathf.Abs(sampledDepth.Value - crosshairDepth.Value) <= 0.10f)
                {
                    // Check outer ring sample if available
                    float? outerDepth = depthProvider.SampleDepthMeters(new Vector2(Mathf.Clamp01(compBox.xMin - 0.05f), compCenter.y));
                    if (outerDepth.HasValue && Mathf.Abs(outerDepth.Value - sampledDepth.Value) <= 0.10f)
                    {
                        flatPenalty = 0.60f;
                    }
                }

                float stalenessFactor = Mathf.Clamp01(1.0f - (ageMs / Mathf.Max(1f, cfg.MaxDetectionAgeMs)) * 0.25f);
                float conf = Mathf.Clamp01(det.Score * keypointFactor * depthConsistency * sizeConsistency * stalenessFactor * flatPenalty);

                if (conf < cfg.MinHitConfidence)
                {
                    anyLowConfidence = true;
                    continue;
                }

                if (personDist < bestDist || (Mathf.Approximately(personDist, bestDist) && det.Score > bestScore))
                {
                    bestIndex = i;
                    bestDist = personDist;
                    bestScore = det.Score;
                    bestZone = zone;
                    bestDepthSource = depthSrc;
                    bestConfidence = conf;
                    bestUsedKeypoints = det.HasKeypoints;
                }
            }

            if (bestIndex >= 0)
            {
                result.Hit = true;
                result.Zone = bestZone;
                result.Distance = bestDist;
                result.Confidence = bestConfidence;
                result.MissReason = MissReason.None;
                result.LocalTrackId = detections.Detections[bestIndex].TrackId;
                result.DepthSource = bestDepthSource;
                result.UsedKeypoints = bestUsedKeypoints;
                return result;
            }

            result.MissReason = anyBlockedByWall ? MissReason.BlockedByGeometry :
                                anyLowConfidence ? MissReason.LowConfidence :
                                anyOutOfRange ? MissReason.OutOfRange : MissReason.NoDetection;
            return result;
        }

        private static bool IntersectsCircle(Rect r, Vector2 c, float radius)
        {
            float cx = Mathf.Clamp(c.x, r.xMin, r.xMax);
            float cy = Mathf.Clamp(c.y, r.yMin, r.yMax);
            float dx = c.x - cx;
            float dy = c.y - cy;
            return (dx * dx + dy * dy) <= (radius * radius);
        }
    }
}
