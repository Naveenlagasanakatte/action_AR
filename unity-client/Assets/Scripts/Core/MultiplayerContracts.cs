using System;
using UnityEngine;

namespace LightWars.Core
{
    public enum NetworkConnectionState : byte
    {
        Disconnected = 0,
        Connecting = 1,
        Handshaking = 2,
        Connected = 3,
        Reconnecting = 4,
        Failed = 5
    }

    public enum MultiplayerGameMode : byte
    {
        FreeForAll = 0,
        Teams = 1
    }

    public enum MatchPhase : byte
    {
        Lobby = 0,
        Calibrating = 1,
        Active = 2,
        Ended = 3
    }

    public enum ShotAckResult : byte
    {
        Accepted = 0,
        Missed = 1,
        Rejected = 2,
        Throttled = 3,
        FriendlyFire = 4
    }

    public enum DisconnectReason : byte
    {
        None = 0,
        UserLeft = 1,
        Timeout = 2,
        ServerRejected = 3,
        ServerKicked = 4,
        ReliableQueueOverflow = 5,
        TransportError = 6,
        SessionExpired = 7
    }

    public enum CalibrationState : byte
    {
        NotStarted = 0,
        CheckingAR = 1,
        AcquiringAnchor = 2,
        Calibrated = 3,
        DriftDetected = 4,
        Failed = 5
    }

    [Serializable]
    public struct AuthTokens
    {
        public string AccessToken;
        public string RefreshToken;
        public int ExpiresInSeconds;
        public string UserId;
        public string DisplayName;
    }

    [Serializable]
    public struct ClientConfigInfo
    {
        public string MinClientVersion;
        public string ServerTimeIso;
        public int RoomTtlSeconds;
        public bool ForceUpdateRequired;
    }

    [Serializable]
    public struct RoomPlayerInfo
    {
        public string UserId;
        public string DisplayName;
        public byte Team;
        public bool Ready;
        public bool IsHost;
        public string JoinedAtIso;
    }

    [Serializable]
    public struct RoomInfo
    {
        public string Code;
        public MultiplayerGameMode Mode;
        public string State;
        public int Capacity;
        public string HostId;
        public string MatchId;
        public string MatchServerHost;
        public int MatchServerPort;
        public string MatchServerRegion;
        public string ExpiresAtIso;
        public RoomPlayerInfo[] Players;
    }

    [Serializable]
    public struct MatchPlayerState
    {
        public byte Slot;
        public string UserId;
        public string DisplayName;
        public byte Team;
        public ushort Hp;
        public ushort Shield;
        public ushort Ammo;
        public ushort Kills;
        public ushort Deaths;
        public bool Alive;
        public Vector3 SharedPosition;
        public float YawDegrees;
        public float PitchDegrees;
        public bool IsAiming;
        public bool IsReloading;
        public double LastUpdateTimeSec;
    }

    [Serializable]
    public struct NetworkStateSnapshot
    {
        public MatchPhase Phase;
        public ushort RemainingSec;
        public byte PlayerCount;
        public MatchPlayerState[] Players;
        public double ServerTimeSec;
    }

    /// <summary>
    /// Platform-neutral UDP transport abstraction so unit/integration tests
    /// can inject FakeNetworkTransport with deterministic loss/latency/reorder.
    /// </summary>
    public interface INetworkTransport : IDisposable
    {
        bool IsOpen { get; }
        int LocalPort { get; }
        bool Open(string remoteHost, int remotePort);
        void Close();
        bool Send(byte[] buffer, int length);
        bool TryReceive(byte[] buffer, out int length);
    }

    /// <summary>
    /// Secure token persistence interface. Production builds use iOS Keychain
    /// or Android Keystore-backed encrypted storage (never raw PlayerPrefs for tokens).
    /// </summary>
    public interface ITokenStore
    {
        void SaveRefreshToken(string refreshToken);
        string LoadRefreshToken();
        void Clear();
    }

    /// <summary>
    /// Shared-anchor abstraction for multiplayer AR alignment.
    /// Real cross-device alignment requires a cloud/VPS anchor or QR+marker calibration;
    /// development fallback is explicitly labelled as single-origin/host-origin.
    /// </summary>
    public interface ISharedAnchorProvider
    {
        CalibrationState State { get; }
        bool IsFallbackMode { get; }
        string ProviderName { get; }
        Pose SharedOriginPose { get; }
        float EstimatedDriftMeters { get; }
        void BeginCalibration(string roomCode);
        void ResetCalibration();
        Vector3 WorldToShared(Vector3 arWorldPosition);
        Vector3 SharedToWorld(Vector3 sharedPosition);
    }

    /// <summary>
    /// Provides current remote player poses in AR world space for target attribution.
    /// </summary>
    public interface IRemotePlayerPoseSource
    {
        int GetActivePlayers(MatchPlayerState[] buffer);
        byte LocalPlayerSlot { get; }
        byte LocalPlayerTeam { get; }
        MultiplayerGameMode CurrentMode { get; }
    }

    /// <summary>
    /// Decoupled lobby & match entry gateway implemented by LightWars.Net and consumed by Meta/UI.
    /// </summary>
    public interface ILobbyGateway
    {
        bool IsAuthenticated { get; }
        bool HasActiveRoom { get; }
        RoomInfo CurrentRoom { get; }
        void AuthenticateGuest(string displayName = null);
        void CreateRoom(MultiplayerGameMode mode);
        void JoinRoom(string roomCode);
        void RefreshRoom();
        void SetReady(bool ready);
        void LeaveRoom();
        void StartMatch();
        void RetryMatchConnection();
    }
}
