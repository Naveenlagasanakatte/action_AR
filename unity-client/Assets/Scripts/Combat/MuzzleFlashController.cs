using LightWars.Core;
using UnityEngine;

namespace LightWars.Combat
{
    /// <summary>
    /// 2-3 frame muzzle flash + brief screen-edge light scaled inversely to ambient brightness
    /// from LightEstimateEvent (stronger in dim rooms, weaker in bright sun), capped <= 100 ms.
    /// </summary>
    public sealed class MuzzleFlashController : MonoBehaviour
    {
        public const float MaxFlashDurationSeconds = 0.10f;

        [SerializeField] private GameObject flashMesh;
        [SerializeField] private int flashFrames = 3;

        private int _framesRemaining;
        private float _elapsedSinceFlash;
        private float _ambientBrightness = 0.5f;
        private QualityTier _tier = QualityTier.High;

        public float ScreenEdgeGlowAlpha { get; private set; }

        public static float ComputeAmbientScaledIntensity(float normalizedBrightness, QualityTier tier)
        {
            float scaled = Mathf.Lerp(1.35f, 0.35f, Mathf.Clamp01(normalizedBrightness));
            return tier == QualityTier.Low ? scaled * 0.5f : scaled;
        }

        public void OnLightEstimate(LightEstimateEvent evt) => _ambientBrightness = evt.NormalizedBrightness;
        public void OnTierChanged(TierChangedEvent evt) => _tier = evt.Tier;

        public void TriggerFlash(float weaponFlashScale = 1.0f)
        {
            float intensity = ComputeAmbientScaledIntensity(_ambientBrightness, _tier) * weaponFlashScale;
            ScreenEdgeGlowAlpha = SafetyClampedEdgeAlpha(intensity);
            _framesRemaining = Mathf.Clamp(flashFrames, 2, 3);
            _elapsedSinceFlash = 0f;
            if (flashMesh != null) flashMesh.SetActive(true);
        }

        public static float SafetyClampedEdgeAlpha(float intensity) => Mathf.Clamp(intensity * 0.22f, 0f, 0.35f);

        private void LateUpdate()
        {
            if (_framesRemaining <= 0 && ScreenEdgeGlowAlpha <= 0f) return;

            _elapsedSinceFlash += Time.deltaTime;
            if (_framesRemaining > 0) _framesRemaining--;

            if (_framesRemaining <= 0 || _elapsedSinceFlash >= MaxFlashDurationSeconds)
            {
                if (flashMesh != null) flashMesh.SetActive(false);
                ScreenEdgeGlowAlpha = 0f;
            }
        }
    }
}
