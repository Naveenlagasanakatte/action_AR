using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    /// <summary>
    /// Directional red vignette (<= 300 ms peak, never blocks real-world view),
    /// low-health heartbeat indicator, and off-screen incoming threat arrow.
    /// Communicates strictly via Core events.
    /// </summary>
    public sealed class DamageFeedbackUI : MonoBehaviour
    {
        public const float MaxVignetteSeconds = 0.30f;

        [SerializeField] private Image directionalVignette;
        [SerializeField] private RectTransform threatArrow;

        private EventBus _bus;
        private float _vignetteTimer;

        private void OnEnable()
        {
            if (Bootstrap.Services != null && Bootstrap.Services.TryGet(out _bus))
            {
                _bus.Subscribe<DamageTakenEvent>(OnDamageTaken);
                _bus.Subscribe<IncomingThreatArrowEvent>(OnIncomingThreat);
            }
        }

        private void OnDisable()
        {
            _bus?.Unsubscribe<DamageTakenEvent>(OnDamageTaken);
            _bus?.Unsubscribe<IncomingThreatArrowEvent>(OnIncomingThreat);
        }

        private void OnDamageTaken(DamageTakenEvent evt)
        {
            _vignetteTimer = MaxVignetteSeconds;
            if (directionalVignette != null)
            {
                Color c = directionalVignette.color;
                c.a = 0.45f;
                directionalVignette.color = c;
            }
        }

        private void OnIncomingThreat(IncomingThreatArrowEvent evt)
        {
            if (threatArrow == null) return;
            threatArrow.gameObject.SetActive(evt.Active);
            if (evt.Active)
            {
                threatArrow.localRotation = Quaternion.Euler(0f, 0f, -evt.RelativeAngleDeg);
            }
        }

        private void Update()
        {
            if (_vignetteTimer <= 0f || directionalVignette == null) return;
            _vignetteTimer = Mathf.Max(0f, _vignetteTimer - Time.deltaTime);
            Color c = directionalVignette.color;
            c.a = 0.45f * (_vignetteTimer / MaxVignetteSeconds);
            directionalVignette.color = c;
        }
    }
}
