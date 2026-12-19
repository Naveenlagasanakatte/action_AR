using LightWars.Core;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace LightWars.AR.Realism
{
    /// <summary>
    /// Binds ARFoundation 6.0.4 environmentDepthTexture globally for virtual shaders,
    /// falls back to plane-mesh occlusion on Low tier or non-depth devices, and exposes a Depth Debug View.
    /// </summary>
    public sealed class AROcclusionController : MonoBehaviour
    {
        public static readonly ProfilerMarker SetupMarker = new ProfilerMarker("LightWars.Occlusion.Setup");

        private static readonly int EnvDepthTexId = Shader.PropertyToID("_LightWarsEnvDepthTex");
        private static readonly int UseEnvDepthId = Shader.PropertyToID("_LightWarsUseEnvDepth");
        private static readonly int DepthDebugId = Shader.PropertyToID("_LightWarsDepthDebug");
        private static readonly int GrainIntensityId = Shader.PropertyToID("_LightWarsGrainIntensity");

        [SerializeField] private AROcclusionManager occlusionManager;
        [SerializeField] private ARPlaneManager planeManager;
        [SerializeField] private Material planeOcclusionMaterial;

        public bool UsingDepthOcclusion { get; private set; }
        public bool UsingPlaneFallback { get; private set; }
        public bool DepthDebugView { get; set; }

        private QualityTier _tier = QualityTier.High;

        public void SetQualityTier(QualityTier tier)
        {
            _tier = tier;
            float grain = tier == QualityTier.High ? 0.035f : (tier == QualityTier.Med ? 0.02f : 0f);
            Shader.SetGlobalFloat(GrainIntensityId, grain);
        }

        private void LateUpdate()
        {
            using (SetupMarker.Auto())
            {
                Texture depthTex = occlusionManager != null ? occlusionManager.environmentDepthTexture : null;
                bool useDepth = _tier != QualityTier.Low && depthTex != null;

                UsingDepthOcclusion = useDepth;
                UsingPlaneFallback = !useDepth;

                Shader.SetGlobalFloat(UseEnvDepthId, useDepth ? 1f : 0f);
                Shader.SetGlobalFloat(DepthDebugId, DepthDebugView ? 1f : 0f);
                if (depthTex != null)
                {
                    Shader.SetGlobalTexture(EnvDepthTexId, depthTex);
                }

                if (planeManager != null && planeOcclusionMaterial != null)
                {
                    foreach (ARPlane plane in planeManager.trackables)
                    {
                        var mr = plane.GetComponent<MeshRenderer>();
                        if (mr != null) mr.enabled = UsingPlaneFallback;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Smoothly drives main directional light and ambient probe from Phase 2 LightEstimateEvent (~0.5s smoothing).
    /// </summary>
    public sealed class ARLightingController : MonoBehaviour
    {
        [SerializeField] private Light mainLight;
        [SerializeField] private float smoothingTimeSec = 0.5f;

        private float _targetIntensity = 1.0f;
        private Color _targetColor = Color.white;
        private Vector3 _targetDir = new Vector3(0.3f, -0.85f, 0.4f).normalized;
        private EventBus _bus;

        private void OnEnable()
        {
            if (Bootstrap.Services != null && Bootstrap.Services.TryGet(out _bus))
            {
                _bus.Subscribe<LightEstimateEvent>(OnLightEstimate);
            }
        }

        private void OnDisable() => _bus?.Unsubscribe<LightEstimateEvent>(OnLightEstimate);

        private void OnLightEstimate(LightEstimateEvent evt)
        {
            _targetIntensity = Mathf.Lerp(0.25f, 2.2f, evt.NormalizedBrightness);
            if (evt.ColorCorrection.HasValue) _targetColor = evt.ColorCorrection.Value;
            else if (evt.ColorTemperatureKelvin.HasValue)
            {
                _targetColor = Mathf.CorrelatedColorTemperatureToRGB(Mathf.Clamp(evt.ColorTemperatureKelvin.Value, 2000f, 10000f));
            }
            if (evt.MainLightDirection.HasValue && evt.MainLightDirection.Value.sqrMagnitude > 1e-4f)
            {
                _targetDir = evt.MainLightDirection.Value.normalized;
            }
        }

        private void Update()
        {
            if (mainLight == null) return;
            float t = 1f - Mathf.Exp(-(1f / Mathf.Max(0.05f, smoothingTimeSec)) * Time.deltaTime);
            mainLight.intensity = Mathf.Lerp(mainLight.intensity, _targetIntensity, t);
            mainLight.color = Color.Lerp(mainLight.color, _targetColor, t);
            mainLight.transform.rotation = Quaternion.Slerp(mainLight.transform.rotation, Quaternion.LookRotation(_targetDir, Vector3.up), t);
        }
    }

    public enum ReverbZoneKind { Indoor = 0, Outdoor = 1 }

    /// <summary>
    /// Estimates indoor vs outdoor acoustics from detected plane count and sampled depth distances.
    /// </summary>
    public static class ReverbEstimator
    {
        public static ReverbZoneKind Estimate(int planeCount, float? forwardDepthMeters, ReverbZoneKind? manualOverride = null)
        {
            if (manualOverride.HasValue) return manualOverride.Value;
            if (planeCount >= 3 || (forwardDepthMeters.HasValue && forwardDepthMeters.Value < 10f))
            {
                return ReverbZoneKind.Indoor;
            }
            return ReverbZoneKind.Outdoor;
        }
    }
}
