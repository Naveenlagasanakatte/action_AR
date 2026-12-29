using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    public sealed class ModeSelectionScreen : MonoBehaviour
    {
        [SerializeField] private Text modeDescriptionText;
        [SerializeField] private Text readinessText;

        private INavigationService _nav;
        private ILobbyGateway _lobby;

        private void Awake()
        {
            Bootstrap.Services?.TryGet<INavigationService>(out _nav);
            Bootstrap.Services?.TryGet<ILobbyGateway>(out _lobby);
        }

        public void OnSelectSolo()
        {
            if (modeDescriptionText != null)
            {
                modeDescriptionText.text = "SOLO WAVES: Fight escalating AR drone waves and the Warden Boss.";
            }
            if (readinessText != null) readinessText.text = "Ready for Safety Check.";
        }

        public void OnSelectFfa()
        {
            if (modeDescriptionText != null)
            {
                modeDescriptionText.text = "FREE-FOR-ALL (2-4 Players): Every player competes independently.";
            }
            _lobby?.CreateRoom(MultiplayerGameMode.FreeForAll);
        }

        public void OnSelectTeams()
        {
            if (modeDescriptionText != null)
            {
                modeDescriptionText.text = "TEAMS (Up to 6 Players, 3v3): Coordinate with teammates; friendly fire disabled.";
            }
            _lobby?.CreateRoom(MultiplayerGameMode.Teams);
        }

        public void OnClickProceedToSafetyGate()
        {
            _nav?.NavigateTo(ScreenId.SafetyGate);
        }
    }
}
