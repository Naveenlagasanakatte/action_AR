using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    public sealed class SplashScreen : MonoBehaviour
    {
        [SerializeField] private Text statusText;
        [SerializeField] private Button retryButton;

        private EventBus _bus;
        private ILobbyGateway _lobby;
        private INavigationService _nav;

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
            Bootstrap.Services?.TryGet<ILobbyGateway>(out _lobby);
            Bootstrap.Services?.TryGet<INavigationService>(out _nav);
            if (retryButton != null) retryButton.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            _bus.Subscribe<AuthStateChangedEvent>(OnAuthStateChanged);
            BeginStartup();
        }

        private void OnDisable()
        {
            _bus.Unsubscribe<AuthStateChangedEvent>(OnAuthStateChanged);
        }

        public void BeginStartup()
        {
            if (statusText != null) statusText.text = "Initializing Light Wars AR...";
            if (retryButton != null) retryButton.gameObject.SetActive(false);
            _lobby?.AuthenticateGuest();
        }

        private void OnAuthStateChanged(AuthStateChangedEvent evt)
        {
            if (evt.IsAuthenticated)
            {
                _nav?.ClearTo(ScreenId.HomeHub);
            }
            else
            {
                if (statusText != null) statusText.text = evt.ErrorMessage ?? "Backend unavailable. Retry or play Solo.";
                if (retryButton != null) retryButton.gameObject.SetActive(true);
            }
        }
    }
}
