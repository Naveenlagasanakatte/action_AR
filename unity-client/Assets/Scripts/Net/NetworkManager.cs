using System.Threading.Tasks;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Net
{
    /// <summary>
    /// Scene-level coordinator owning the FastAPI client, UDP connection manager,
    /// session, state synchronizer, and multiplayer shot sink.
    /// </summary>
    public sealed class NetworkManager : MonoBehaviour, ILobbyGateway
    {
        [SerializeField] private string backendBaseUrl = "http://localhost:8000";
        [SerializeField] private string clientVersion = "0.1.0";
        [SerializeField] private float playerStateSendHz = 20f;

        private EventBus _bus;
        private ITimeSource _time;
        private ISharedAnchorProvider _anchorProvider;
        private RoomInfo _currentRoom;
        private string _lastTicket;

        public HttpApiClient ApiClient { get; private set; }
        public NetworkSessionManager Session { get; private set; }
        public NetworkStateSynchronizer Synchronizer { get; private set; }
        public NetworkConnectionManager Connection { get; private set; }
        public MultiplayerShotSink ShotSink { get; private set; }

        public bool IsAuthenticated => ApiClient != null && ApiClient.HasAccessToken;
        public bool HasActiveRoom => !string.IsNullOrEmpty(_currentRoom.Code);
        public RoomInfo CurrentRoom => _currentRoom;

        private double _nextStateSendSec;
        private Camera _arCamera;

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
            _time = Bootstrap.Services != null && Bootstrap.Services.TryGet<ITimeSource>(out var t) ? t : new UnityTimeSource();

            var tokenStore = new SecureTokenStore();
            ApiClient = new HttpApiClient(backendBaseUrl, tokenStore, null, _time);

            Session = new NetworkSessionManager();
            var dispatcher = new NetworkEventDispatcher(_bus);
            Synchronizer = new NetworkStateSynchronizer(Session, dispatcher);
            Connection = new NetworkConnectionManager(
                new UdpNetworkTransport(),
                _time,
                Session,
                Synchronizer,
                dispatcher);

            Bootstrap.Services?.Register<IRemotePlayerPoseSource>(Synchronizer);
            Bootstrap.Services?.Register<ILobbyGateway>(this);
        }

        private void Start()
        {
            Bootstrap.Services?.TryGet<ISharedAnchorProvider>(out _anchorProvider);
            _arCamera = Camera.main;

            IHitResolver hitResolver = Bootstrap.Services != null && Bootstrap.Services.TryGet<IHitResolver>(out var hr) ? hr : null;
            ITargetAttributor attributor = Bootstrap.Services != null && Bootstrap.Services.TryGet<ITargetAttributor>(out var attr)
                ? attr
                : new DefaultUnknownTargetAttributor();

            ShotSink = new MultiplayerShotSink(Connection, hitResolver, attributor, _bus);
        }

        private void Update()
        {
            Connection.Tick(Time.unscaledDeltaTime);

            if (Connection.State == NetworkConnectionState.Connected &&
                _time.NowSeconds >= _nextStateSendSec)
            {
                _nextStateSendSec = _time.NowSeconds + (1.0 / Mathf.Max(1f, playerStateSendHz));
                SendLocalPlayerState();
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (Connection == null) return;
            if (paused) Connection.OnAppBackgrounded();
            else Connection.OnAppForegrounded();
        }

        private void OnDestroy()
        {
            Connection?.Disconnect(DisconnectReason.UserLeft);
            Bootstrap.Services?.Unregister<IRemotePlayerPoseSource>();
            Bootstrap.Services?.Unregister<ILobbyGateway>();
        }

        public string BackendBaseUrl => backendBaseUrl;
        public string ClientVersion => clientVersion;

        public async void AuthenticateGuest(string displayName = null)
        {
            string platform = Application.platform == RuntimePlatform.IPhonePlayer ? "ios" : "android";
            ApiResult<AuthTokens> res = await ApiClient.AuthenticateGuestAsync(platform, clientVersion, displayName);
            _bus.Publish(res.Success
                ? new AuthStateChangedEvent(true, res.Data.UserId, res.Data.DisplayName)
                : new AuthStateChangedEvent(false, null, null, res.ErrorMessage));
        }

        public async void CreateRoom(MultiplayerGameMode mode)
        {
            ApiResult<RoomInfo> res = await ApiClient.CreateRoomAsync(mode);
            HandleRoomResult(res, "Room created.");
        }

        public async void JoinRoom(string roomCode)
        {
            ApiResult<RoomInfo> res = await ApiClient.JoinRoomAsync(roomCode);
            HandleRoomResult(res, "Joined room.");
        }

        public async void RefreshRoom()
        {
            if (!HasActiveRoom) return;
            ApiResult<RoomInfo> res = await ApiClient.GetRoomAsync(_currentRoom.Code);
            HandleRoomResult(res, null);
        }

        public async void SetReady(bool ready)
        {
            if (!HasActiveRoom) return;
            ApiResult<RoomInfo> res = await ApiClient.SetReadyAsync(_currentRoom.Code, ready);
            HandleRoomResult(res, ready ? "Ready" : "Not ready");
        }

        public async void LeaveRoom()
        {
            Connection?.Disconnect(DisconnectReason.UserLeft);
            if (!HasActiveRoom) return;
            string code = _currentRoom.Code;
            _currentRoom = default;
            _lastTicket = null;
            await ApiClient.LeaveRoomAsync(code);
            _bus.Publish(new RoomUpdatedEvent(default, "Left room."));
        }

        public async void StartMatch()
        {
            if (!HasActiveRoom) return;
            ApiResult<RoomInfo> startRes = await ApiClient.StartRoomAsync(_currentRoom.Code);
            if (!startRes.Success)
            {
                _bus.Publish(new LobbyErrorEvent(startRes.ErrorCode, startRes.ErrorMessage));
                return;
            }
            _currentRoom = startRes.Data;
            _bus.Publish(new RoomUpdatedEvent(_currentRoom, "Starting match..."));

            ApiResult<string> ticketRes = await ApiClient.GetMatchTicketAsync(_currentRoom.Code);
            if (!ticketRes.Success)
            {
                _bus.Publish(new LobbyErrorEvent(ticketRes.ErrorCode, ticketRes.ErrorMessage));
                return;
            }
            _lastTicket = ticketRes.Data;
            ConnectToMatch(_currentRoom, _lastTicket);
        }

        public void RetryMatchConnection()
        {
            if (HasActiveRoom && !string.IsNullOrEmpty(_lastTicket))
            {
                ConnectToMatch(_currentRoom, _lastTicket);
            }
        }

        private void HandleRoomResult(ApiResult<RoomInfo> res, string okMessage)
        {
            if (res.Success)
            {
                _currentRoom = res.Data;
                _bus.Publish(new RoomUpdatedEvent(_currentRoom, okMessage));
            }
            else
            {
                _bus.Publish(new LobbyErrorEvent(res.ErrorCode, res.ErrorMessage));
            }
        }

        public void ConnectToMatch(in RoomInfo room, string ticket)
        {
            _currentRoom = room;
            _lastTicket = ticket;
            Synchronizer.Reset();
            Synchronizer.SeedRosterFromRoom(room);
            Connection.Connect(room.MatchServerHost, room.MatchServerPort, room.MatchId, ticket, room.Mode);
        }

        private void SendLocalPlayerState()
        {
            if (_arCamera == null) _arCamera = Camera.main;
            if (_arCamera == null) return;

            Transform camT = _arCamera.transform;
            Vector3 sharedPos = _anchorProvider != null
                ? _anchorProvider.WorldToShared(camT.position)
                : camT.position;

            Vector3 euler = camT.rotation.eulerAngles;
            var ps = new ProtoPlayerState
            {
                PosX = NetworkMessageSerializer.QuantizeCm(sharedPos.x),
                PosY = NetworkMessageSerializer.QuantizeCm(sharedPos.y),
                PosZ = NetworkMessageSerializer.QuantizeCm(sharedPos.z),
                Yaw = NetworkMessageSerializer.QuantizeAngleDeg(euler.y),
                Pitch = NetworkMessageSerializer.QuantizeAngleDeg(euler.x),
                Flags = 0
            };
            Connection.SendPlayerState(ps);
        }
    }
}
