using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    /// <summary>
    /// Displays a non-intrusive toast ("Reduced effects to keep your phone cool") at most once per 5 min,
    /// plus a Critical heat warning banner. Subscribes strictly to Core events.
    /// </summary>
    public sealed class ThermalToastUI : MonoBehaviour
    {
        public const float ToastCooldownSeconds = 300f;

        [SerializeField] private GameObject toastRoot;
        [SerializeField] private Text toastText;
        [SerializeField] private GameObject criticalBannerRoot;

        private EventBus _bus;
        private double _lastToastTime = -1000.0;
        private float _toastHideTimer;

        private void OnEnable()
        {
            if (Bootstrap.Services != null && Bootstrap.Services.TryGet(out _bus))
            {
                _bus.Subscribe<QualityLevelChangedEvent>(OnQualityChanged);
                _bus.Subscribe<HeatCriticalEvent>(OnHeatCritical);
            }
        }

        private void OnDisable()
        {
            _bus?.Unsubscribe<QualityLevelChangedEvent>(OnQualityChanged);
            _bus?.Unsubscribe<HeatCriticalEvent>(OnHeatCritical);
        }

        private void OnQualityChanged(QualityLevelChangedEvent evt)
        {
            if (evt.ToLevel <= evt.FromLevel) return;
            double now = Time.unscaledTimeAsDouble;
            if ((now - _lastToastTime) < ToastCooldownSeconds) return;

            _lastToastTime = now;
            _toastHideTimer = 4.0f;
            if (toastRoot != null) toastRoot.SetActive(true);
            if (toastText != null) toastText.text = "Reduced effects to keep your phone cool";
        }

        private void OnHeatCritical(HeatCriticalEvent evt)
        {
            if (criticalBannerRoot != null) criticalBannerRoot.SetActive(true);
        }

        private void Update()
        {
            if (_toastHideTimer <= 0f) return;
            _toastHideTimer -= Time.deltaTime;
            if (_toastHideTimer <= 0f && toastRoot != null)
            {
                toastRoot.SetActive(false);
            }
        }
    }
}
