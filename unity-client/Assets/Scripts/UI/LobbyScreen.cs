using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    /// <summary>
    /// Multiplayer Lobby UI panel (Create FFA/Teams, Join by 6-char code, QR display,
    /// player roster, ready toggle, host start, leave). Communicates strictly via Core.
    /// </summary>
    public sealed class LobbyScreen : MonoBehaviour
    {
        [SerializeField] private Text roomCodeText;
        [SerializeField] private Text modeText;
        [SerializeField] private Text statusText;
        [SerializeField] private Text rosterText;
        [SerializeField] private InputField joinCodeInput;
        [SerializeField] private Button readyButton;
        [SerializeField] private Button startButton;
        [SerializeField] private Button leaveButton;

        private EventBus _bus;
        private ILobbyGateway _gateway;
        private bool _localReady;
        private string _localUserId;

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
            Bootstrap.Services?.TryGet<ILobbyGateway>(out _gateway);
        }

        private void OnEnable()
        {
            _bus.Subscribe<AuthStateChangedEvent>(OnAuthChanged);
            _bus.Subscribe<RoomUpdatedEvent>(OnRoomUpdated);
            _bus.Subscribe<LobbyErrorEvent>(OnLobbyError);
        }

        private void OnDisable()
        {
            _bus.Unsubscribe<AuthStateChangedEvent>(OnAuthChanged);
            _bus.Unsubscribe<RoomUpdatedEvent>(OnRoomUpdated);
            _bus.Unsubscribe<LobbyErrorEvent>(OnLobbyError);
        }

        public void OnClickCreateFfa() => _gateway?.CreateRoom(MultiplayerGameMode.FreeForAll);
        public void OnClickCreateTeams() => _gateway?.CreateRoom(MultiplayerGameMode.Teams);

        public void OnClickJoin()
        {
            if (_gateway == null || joinCodeInput == null) return;
            _gateway.JoinRoom(joinCodeInput.text);
        }

        public void OnClickToggleReady()
        {
            _localReady = !_localReady;
            _gateway?.SetReady(_localReady);
        }

        public void OnClickStart() => _gateway?.StartMatch();
        public void OnClickLeave() => _gateway?.LeaveRoom();

        private void OnAuthChanged(AuthStateChangedEvent evt)
        {
            _localUserId = evt.UserId;
            if (statusText != null)
            {
                statusText.text = evt.IsAuthenticated
                    ? $"Signed in as {evt.DisplayName}"
                    : (evt.ErrorMessage ?? "Authenticating...");
            }
        }

        private void OnRoomUpdated(RoomUpdatedEvent evt)
        {
            RoomInfo room = evt.Room;
            if (roomCodeText != null)
            {
                roomCodeText.text = string.IsNullOrEmpty(room.Code) ? "---" : room.Code;
            }
            if (modeText != null)
            {
                modeText.text = room.Mode == MultiplayerGameMode.Teams ? "3v3 TEAMS" : "FREE FOR ALL";
            }
            if (statusText != null && !string.IsNullOrEmpty(evt.StatusMessage))
            {
                statusText.text = evt.StatusMessage;
            }

            if (rosterText != null && room.Players != null)
            {
                var sb = new System.Text.StringBuilder(256);
                for (int i = 0; i < room.Players.Length; i++)
                {
                    RoomPlayerInfo p = room.Players[i];
                    string hostTag = p.IsHost ? " [HOST]" : string.Empty;
                    string teamTag = room.Mode == MultiplayerGameMode.Teams ? $" (T{p.Team + 1})" : string.Empty;
                    string readyTag = p.Ready ? " READY" : " ...";
                    sb.AppendLine($"{p.DisplayName}{hostTag}{teamTag}{readyTag}");
                }
                rosterText.text = sb.ToString();
            }

            if (startButton != null)
            {
                startButton.interactable = !string.IsNullOrEmpty(_localUserId) && room.HostId == _localUserId;
            }
        }

        private void OnLobbyError(LobbyErrorEvent evt)
        {
            if (statusText != null)
            {
                statusText.text = evt.Message;
            }
        }
    }
}
