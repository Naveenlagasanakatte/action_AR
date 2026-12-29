using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    /// <summary>
    /// In-game pause menu. Solo mode pauses local simulation; Multiplayer mode warns
    /// that the live server match continues in real time.
    /// </summary>
    public sealed class PauseMenuScreen : MonoBehaviour
    {
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private Text modeNoticeText;

        private EventBus _bus;
        private INavigationService _nav;
        private ILobbyGateway _lobby;
        private bool _isMultiplayer;

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
            Bootstrap.Services?.TryGet<INavigationService>(out _nav);
            Bootstrap.Services?.TryGet<ILobbyGateway>(out _lobby);
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        public void Open(bool isMultiplayer)
        {
            _isMultiplayer = isMultiplayer;
            if (panelRoot != null) panelRoot.SetActive(true);
            if (!isMultiplayer)
            {
                Time.timeScale = 0f;
                if (modeNoticeText != null) modeNoticeText.text = "Solo Match Paused";
            }
            else
            {
                if (modeNoticeText != null) modeNoticeText.text = "Multiplayer Match Active — Server does not pause";
            }
            _bus?.Publish(new MatchLockChangedEvent(true));
        }

        public void OnClickResume()
        {
            if (panelRoot != null) panelRoot.SetActive(false);
            Time.timeScale = 1f;
            _bus?.Publish(new MatchLockChangedEvent(false));
        }

        public void OnClickSettings()
        {
            _nav?.NavigateTo(ScreenId.Settings);
        }

        public void OnClickLeaveMatch()
        {
            Time.timeScale = 1f;
            if (_isMultiplayer) _lobby?.LeaveRoom();
            _nav?.ClearTo(ScreenId.HomeHub);
        }
    }
}
