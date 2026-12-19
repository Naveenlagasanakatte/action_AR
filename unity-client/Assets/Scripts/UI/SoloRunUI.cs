using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    /// <summary>
    /// Minimal Solo countdown safety banner ("Look around: stairs, traffic, fragile objects")
    /// and GameOver summary panel (score, wave reached, accuracy, Retry/Quit).
    /// </summary>
    public sealed class SoloRunUI : MonoBehaviour
    {
        [SerializeField] private GameObject safetyBannerRoot;
        [SerializeField] private Text safetyBannerText;
        [SerializeField] private GameObject gameOverRoot;
        [SerializeField] private Text gameOverSummaryText;

        private EventBus _bus;

        private void OnEnable()
        {
            if (Bootstrap.Services != null && Bootstrap.Services.TryGet(out _bus))
            {
                _bus.Subscribe<RunStateChangedEvent>(OnRunStateChanged);
                _bus.Subscribe<RunEndedEvent>(OnRunEnded);
            }
        }

        private void OnDisable()
        {
            _bus?.Unsubscribe<RunStateChangedEvent>(OnRunStateChanged);
            _bus?.Unsubscribe<RunEndedEvent>(OnRunEnded);
        }

        private void OnRunStateChanged(RunStateChangedEvent evt)
        {
            if (safetyBannerRoot != null)
            {
                bool showSafety = evt.State == RunState.Countdown;
                safetyBannerRoot.SetActive(showSafety);
                if (showSafety && safetyBannerText != null)
                {
                    safetyBannerText.text = "Look around: stairs, traffic, fragile objects";
                }
            }

            if (gameOverRoot != null && evt.State == RunState.Playing)
            {
                gameOverRoot.SetActive(false);
            }
        }

        private void OnRunEnded(RunEndedEvent evt)
        {
            if (gameOverRoot != null) gameOverRoot.SetActive(true);
            if (gameOverSummaryText != null)
            {
                gameOverSummaryText.text = $"Score: {evt.FinalScore}\nWave: {evt.WaveReached}\nAccuracy: {evt.Accuracy01:P0}";
            }
        }
    }
}
