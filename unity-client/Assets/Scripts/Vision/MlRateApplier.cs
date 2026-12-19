using System;
using LightWars.Core;

namespace LightWars.Vision
{
    /// <summary>
    /// Applies Governor ML rate/budget and scales VisionShotSink's stale-detection limit:
    /// maxDetectionAgeMs = max(150, 1.5 * detectorPeriodMs + measuredInferenceWallMs).
    /// </summary>
    public sealed class MlRateApplier : IQualityApplier
    {
        private readonly IVisionRateControl _rateControl;
        private readonly VisionShotSink _shotSink;
        public float MeasuredInferenceWallMs { get; set; } = 12f;

        public MlRateApplier(IVisionRateControl rateControl, VisionShotSink shotSink)
        {
            _rateControl = rateControl;
            _shotSink = shotSink;
        }

        public static float ComputeScaledMaxAgeMs(float mlRateHz, float inferenceWallMs)
        {
            if (mlRateHz <= 0.1f) return 150f;
            float periodMs = 1000f / mlRateHz;
            return Math.Max(150f, 1.5f * periodMs + Math.Max(0f, inferenceWallMs));
        }

        public void Apply(in QualitySettingsSnapshot settings)
        {
            _rateControl?.SetRateHz(settings.MlRateHz);
            _rateControl?.SetBudgetMsPerFrame(settings.MlBudgetMs);
            if (_shotSink != null)
            {
                HitEvalConfig cfg = _shotSink.Config;
                cfg.MaxDetectionAgeMs = ComputeScaledMaxAgeMs(settings.MlRateHz, MeasuredInferenceWallMs);
                _shotSink.Config = cfg;
            }
        }
    }
}
