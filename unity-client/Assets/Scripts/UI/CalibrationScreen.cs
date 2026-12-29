using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    /// <summary>
    /// Displays AR multiplayer calibration status, fallback mode notice,
    /// anchor drift warnings, and recalibrate button.
    /// </summary>
    public sealed class CalibrationScreen : MonoBehaviour
    {
        [SerializeField] private Text stateText;
        [SerializeField] private Text fallbackBannerText;
        [SerializeField] private Button recalibrateButton;

        private EventBus _bus;
        private ISharedAnchorProvider _anchor;

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
            Bootstrap.Services?.TryGet<ISharedAnchorProvider>(out _anchor);
        }

        private void OnEnable()
        {
            _bus.Subscribe<CalibrationStateChangedEvent>(OnCalibrationChanged);
        }

        private void OnDisable()
        {
            _bus.Unsubscribe<CalibrationStateChangedEvent>(OnCalibrationChanged);
        }

        public void OnClickRecalibrate()
        {
            _anchor?.ResetCalibration();
            _anchor?.BeginCalibration(string.Empty);
        }

        private void OnCalibrationChanged(CalibrationStateChangedEvent evt)
        {
            if (stateText != null)
            {
                stateText.text = $"{evt.State}: {evt.Message}";
            }
            if (fallbackBannerText != null)
            {
                fallbackBannerText.gameObject.SetActive(evt.IsFallbackMode);
                if (evt.IsFallbackMode)
                {
                    fallbackBannerText.text = "DEV FALLBACK: Local origin only. Cross-device AR requires Cloud Anchor / QR.";
                }
            }
            if (recalibrateButton != null)
            {
                recalibrateButton.interactable = evt.State != CalibrationState.CheckingAR;
            }
        }
    }
}
