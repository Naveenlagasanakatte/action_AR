using LightWars.Core;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace LightWars.AR.Lighting
{
    /// <summary>
    /// Reads ARCameraFrameEventArgs.lightEstimation (ARCore averageBrightness + iOS lumens fallback),
    /// publishes LightEstimateEvent on EventBus, and emits hysteretic LowLightEvent / LightRestoredEvent.
    /// </summary>
    public sealed class LightMonitor : MonoBehaviour
    {
        [SerializeField] private ARCameraManager cameraManager;
        [SerializeField] private LightMonitorConfig config;

        private EventBus _eventBus;
        private LightMonitorProcessor _processor;

        public float CurrentNormalizedBrightness => _processor?.CurrentNormalizedBrightness ?? 0.5f;
        public bool IsLowLight => _processor?.IsLowLight ?? false;

        private void Awake()
        {
            float enter = config != null ? config.LowLightEnterThreshold : 0.22f;
            float exit = config != null ? config.LowLightExitThreshold : 0.32f;
            float dwell = config != null ? config.MinimumDwellSeconds : 1.5f;
            float maxLumens = config != null ? config.IosMaxReferenceLumens : 2000f;

            Bootstrap.Services?.TryGet(out _eventBus);
            _processor = new LightMonitorProcessor(_eventBus ?? new EventBus(), enter, exit, dwell, maxLumens);
        }

        private void OnEnable()
        {
            if (cameraManager != null)
            {
                cameraManager.frameReceived += OnFrameReceived;
            }
        }

        private void OnDisable()
        {
            if (cameraManager != null)
            {
                cameraManager.frameReceived -= OnFrameReceived;
            }
        }

        private void OnFrameReceived(ARCameraFrameEventArgs args)
        {
            ARLightEstimationData le = args.lightEstimation;
            _processor?.ProcessSample(
                le.averageBrightness,
                le.averageIntensityInLumens,
                le.averageColorTemperature,
                le.colorCorrection,
                le.mainLightDirection,
                le.mainLightIntensityLumens,
                Time.unscaledTimeAsDouble);
        }
    }

    /// <summary>
    /// Pure-C# light normalization & hysteresis processor for EditMode unit testing.
    /// </summary>
    public sealed class LightMonitorProcessor
    {
        private readonly EventBus _eventBus;
        private readonly float _enterThreshold;
        private readonly float _exitThreshold;
        private readonly float _minDwellSeconds;
        private readonly float _iosMaxLumens;

        private double _candidateStartTime = -1.0;
        private bool _hasCandidate;

        public float CurrentNormalizedBrightness { get; private set; } = 0.5f;
        public bool IsLowLight { get; private set; }

        public LightMonitorProcessor(
            EventBus eventBus,
            float enterThreshold = 0.22f,
            float exitThreshold = 0.32f,
            float minDwellSeconds = 1.5f,
            float iosMaxLumens = 2000f)
        {
            _eventBus = eventBus;
            _enterThreshold = enterThreshold;
            _exitThreshold = Mathf.Max(enterThreshold + 0.02f, exitThreshold);
            _minDwellSeconds = Mathf.Max(0f, minDwellSeconds);
            _iosMaxLumens = Mathf.Max(100f, iosMaxLumens);
        }

        public static float NormalizeIosLumens(float lumens, float maxReferenceLumens = 2000f)
        {
            if (lumens <= 0f) return 0f;
            return Mathf.Clamp01(Mathf.Log10(1f + lumens) / Mathf.Log10(1f + Mathf.Max(100f, maxReferenceLumens)));
        }

        public void ProcessSample(
            float? averageBrightness,
            float? averageIntensityLumens,
            float? colorTempKelvin,
            Color? colorCorrection,
            Vector3? mainLightDir,
            float? mainLightIntensityLumens,
            double nowSeconds)
        {
            float normalized = CurrentNormalizedBrightness;
            if (averageBrightness.HasValue)
            {
                normalized = Mathf.Clamp01(averageBrightness.Value);
            }
            else if (averageIntensityLumens.HasValue)
            {
                normalized = NormalizeIosLumens(averageIntensityLumens.Value, _iosMaxLumens);
            }

            CurrentNormalizedBrightness = normalized;

            _eventBus?.Publish(new LightEstimateEvent(
                normalized,
                averageBrightness,
                averageIntensityLumens,
                colorTempKelvin,
                colorCorrection,
                mainLightDir,
                mainLightIntensityLumens));

            EvaluateHysteresis(normalized, nowSeconds);
        }

        private void EvaluateHysteresis(float normalized, double nowSeconds)
        {
            bool wantsTransition = IsLowLight
                ? normalized >= _exitThreshold
                : normalized <= _enterThreshold;

            if (!wantsTransition)
            {
                _hasCandidate = false;
                return;
            }

            if (!_hasCandidate)
            {
                _hasCandidate = true;
                _candidateStartTime = nowSeconds;
            }

            if ((nowSeconds - _candidateStartTime) >= _minDwellSeconds)
            {
                _hasCandidate = false;
                IsLowLight = !IsLowLight;
                if (IsLowLight)
                {
                    _eventBus?.Publish(new LowLightEvent(normalized));
                }
                else
                {
                    _eventBus?.Publish(new LightRestoredEvent(normalized));
                }
            }
        }
    }
}
