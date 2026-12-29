using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    public sealed class LwToastAndModal : MonoBehaviour
    {
        [SerializeField] private GameObject toastRoot;
        [SerializeField] private Text toastText;
        [SerializeField] private float toastDurationSec = 3.0f;

        [Header("Loading / Error / Empty Panel")]
        [SerializeField] private GameObject statePanelRoot;
        [SerializeField] private Text stateMessageText;
        [SerializeField] private Button retryButton;

        private EventBus _bus;
        private float _hideAt;
        private System.Action _retryAction;

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
            if (toastRoot != null) toastRoot.SetActive(false);
            if (statePanelRoot != null) statePanelRoot.SetActive(false);
        }

        private void OnEnable()
        {
            _bus.Subscribe<ToastMessageEvent>(OnToast);
        }

        private void OnDisable()
        {
            _bus.Unsubscribe<ToastMessageEvent>(OnToast);
        }

        private void Update()
        {
            if (toastRoot != null && toastRoot.activeSelf && Time.unscaledTime >= _hideAt)
            {
                toastRoot.SetActive(false);
            }
        }

        public void ShowLoading(string message = "Loading...")
        {
            if (statePanelRoot != null) statePanelRoot.SetActive(true);
            if (stateMessageText != null) stateMessageText.text = message;
            if (retryButton != null) retryButton.gameObject.SetActive(false);
        }

        public void ShowError(string message, System.Action onRetry = null)
        {
            _retryAction = onRetry;
            if (statePanelRoot != null) statePanelRoot.SetActive(true);
            if (stateMessageText != null) stateMessageText.text = message;
            if (retryButton != null) retryButton.gameObject.SetActive(onRetry != null);
        }

        public void HideStatePanel()
        {
            if (statePanelRoot != null) statePanelRoot.SetActive(false);
        }

        public void OnClickRetry() => _retryAction?.Invoke();

        private void OnToast(ToastMessageEvent evt)
        {
            if (toastRoot == null || toastText == null) return;
            toastRoot.SetActive(true);
            toastText.text = evt.Message;
            toastText.color = evt.IsError ? DesignTokens.StatusDanger : DesignTokens.PrimaryCyan;
            _hideAt = Time.unscaledTime + toastDurationSec;
        }
    }
}
