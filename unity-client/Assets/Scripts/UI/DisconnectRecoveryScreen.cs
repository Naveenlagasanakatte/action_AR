using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    /// <summary>
    /// User-friendly recovery overlay for UDP disconnect, timeout, kick, or room expiry.
    /// </summary>
    public sealed class DisconnectRecoveryScreen : MonoBehaviour
    {
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private Text titleText;
        [SerializeField] private Text detailText;
        [SerializeField] private Button retryButton;

        private EventBus _bus;
        private ILobbyGateway _gateway;

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
            Bootstrap.Services?.TryGet<ILobbyGateway>(out _gateway);
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        private void OnEnable()
        {
            _bus.Subscribe<NetworkConnectionChangedEvent>(OnConnectionChanged);
        }

        private void OnDisable()
        {
            _bus.Unsubscribe<NetworkConnectionChangedEvent>(OnConnectionChanged);
        }

        public void OnClickRetry() => _gateway?.RetryMatchConnection();
        public void OnClickReturnToLobby()
        {
            if (panelRoot != null) panelRoot.SetActive(false);
            _gateway?.LeaveRoom();
        }

        private void OnConnectionChanged(NetworkConnectionChangedEvent evt)
        {
            if (panelRoot == null) return;

            bool show = evt.State == NetworkConnectionState.Reconnecting ||
                        evt.State == NetworkConnectionState.Failed;
            panelRoot.SetActive(show);
            if (!show) return;

            if (titleText != null)
            {
                titleText.text = evt.State == NetworkConnectionState.Reconnecting
                    ? "Reconnecting to Match..."
                    : "Connection Lost";
            }
            if (detailText != null)
            {
                detailText.text = $"Reason: {evt.Reason}";
            }
            if (retryButton != null)
            {
                retryButton.gameObject.SetActive(evt.State == NetworkConnectionState.Failed);
            }
        }
    }
}
