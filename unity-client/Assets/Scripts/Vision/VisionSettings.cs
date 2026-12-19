using LightWars.Core;
using UnityEngine;

namespace LightWars.Vision
{
    [CreateAssetMenu(fileName = "VisionSettings", menuName = "LightWars/Vision/Vision Settings")]
    public sealed class VisionSettings : ScriptableObject
    {
        [Header("Rate & Budget by QualityTier")]
        public float highTierHz = 15f;
        public float medTierHz = 10f;
        public float lowTierHz = 6f;
        public float inferenceBudgetMsPerFrame = 3.0f;
        public int warmupRuns = 5;

        [Header("Tracking & Freshness")]
        public float trackerIouThreshold = 0.30f;
        public float trackExpirySec = 0.30f;
        public float firstHitMinScore = 0.70f;
        public float maxDetectionAgeMs = 150f;
        public float maxExtrapolationMs = 100f;

        [Header("Geometry & Confidence")]
        public float forgivenessDeg = 1.5f;
        public float headMultiplier = 1.5f;
        public float bodyMultiplier = 1.0f;
        public float minRangeM = 0.8f;
        public float maxEffectiveRangeM = 15.0f;
        public float depthReliableMaxM = 5.0f;
        public float minHitConfidence = 0.50f;
        public float assumedPersonHeightM = 1.70f;
        public float assumedShoulderWidthM = 0.40f;

        public float GetRateForTier(QualityTier tier) => tier switch
        {
            QualityTier.Low => lowTierHz,
            QualityTier.Med => medTierHz,
            _ => highTierHz
        };
    }
}
