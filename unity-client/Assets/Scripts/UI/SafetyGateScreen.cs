using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    /// <summary>
    /// Mandatory pre-match AR physical safety check before entering Calibration/InGameHud.
    /// Requires explicit user acknowledgement; never guarantees physical environment safety.
    /// </summary>
    public sealed class SafetyGateScreen : MonoBehaviour
    {
        [SerializeField] private Text titleText;
        [SerializeField] private Text checklistText;
        [SerializeField] private Toggle acknowledgeToggle;
        [SerializeField] private Button continueButton;

        private INavigationService _nav;
        private ILocalizationService _loc;

        private void Awake()
        {
            Bootstrap.Services?.TryGet<INavigationService>(out _nav);
            Bootstrap.Services?.TryGet<ILocalizationService>(out _loc);
        }

        private void OnEnable()
        {
            if (acknowledgeToggle != null) acknowledgeToggle.isOn = false;
            if (continueButton != null) continueButton.interactable = false;
            if (titleText != null) titleText.text = _loc != null ? _loc.Get("safety.title") : "SAFETY CHECK BEFORE PLAY";
            if (checklistText != null)
            {
                checklistText.text = _loc != null
                    ? _loc.Get("safety.body")
                    : "Stay in a clear area away from roads, stairs, balconies, and fragile objects. Do not run while looking at your phone.";
            }
        }

        public void OnToggleChanged(bool agreed)
        {
            if (continueButton != null) continueButton.interactable = agreed;
        }

        public void OnClickContinue()
        {
            if (acknowledgeToggle != null && !acknowledgeToggle.isOn) return;
            _nav?.AcknowledgeSafetyGate();
            _nav?.NavigateTo(ScreenId.InGameHud);
        }

        public void OnClickCancel()
        {
            _nav?.ResetSafetyGate();
            _nav?.GoBack();
        }
    }
}
