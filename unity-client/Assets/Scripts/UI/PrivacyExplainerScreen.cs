using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    /// <summary>
    /// Transparent privacy & data-handling explainer grounded in the actual
    /// on-device CameraFrameProvider and FastAPI/Go match architecture.
    /// </summary>
    public sealed class PrivacyExplainerScreen : MonoBehaviour
    {
        [SerializeField] private Text bodyText;
        [SerializeField] private string configuredPrivacyPolicyUrl = "";

        private INavigationService _nav;

        private void Awake()
        {
            Bootstrap.Services?.TryGet<INavigationService>(out _nav);
        }

        private void OnEnable()
        {
            if (bodyText != null)
            {
                bodyText.text =
                    "1. ON-DEVICE CAMERA PROCESSING\n" +
                    "Camera frames (downscaled to 320x320 or 416x416) are processed strictly on your device for AR tracking and person detection. Raw camera images are never uploaded.\n\n" +
                    "2. GAMEPLAY & ACCOUNT DATA\n" +
                    "Multiplayer transmits compact numeric poses, shot claims, and match stats to the authoritative server. Guest/account profiles, loadouts, and verified purchase records are stored on the backend.\n\n" +
                    "3. ACCOUNT DELETION\n" +
                    "You can request account deletion via DELETE /v1/me from Account Settings to anonymize your profile and revoke active tokens.";
            }
        }

        public void OnClickOpenPolicyUrl()
        {
            if (!string.IsNullOrEmpty(configuredPrivacyPolicyUrl))
            {
                Application.OpenURL(configuredPrivacyPolicyUrl);
            }
        }

        public void OnClickBack() => _nav?.GoBack();
    }
}
