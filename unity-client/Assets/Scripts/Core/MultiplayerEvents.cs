namespace LightWars.Core
{
    public readonly struct NetworkConnectionChangedEvent
    {
        public readonly NetworkConnectionState State;
        public readonly DisconnectReason Reason;
        public readonly int RttMs;

        public NetworkConnectionChangedEvent(NetworkConnectionState state, DisconnectReason reason, int rttMs)
        {
            State = state;
            Reason = reason;
            RttMs = rttMs;
        }
    }

    public readonly struct AuthStateChangedEvent
    {
        public readonly bool IsAuthenticated;
        public readonly string UserId;
        public readonly string DisplayName;
        public readonly string ErrorMessage;

        public AuthStateChangedEvent(bool isAuthenticated, string userId, string displayName, string errorMessage = null)
        {
            IsAuthenticated = isAuthenticated;
            UserId = userId;
            DisplayName = displayName;
            ErrorMessage = errorMessage;
        }
    }

    public readonly struct RoomUpdatedEvent
    {
        public readonly RoomInfo Room;
        public readonly string StatusMessage;

        public RoomUpdatedEvent(in RoomInfo room, string statusMessage = null)
        {
            Room = room;
            StatusMessage = statusMessage;
        }
    }

    public readonly struct LobbyErrorEvent
    {
        public readonly string Code;
        public readonly string Message;

        public LobbyErrorEvent(string code, string message)
        {
            Code = code;
            Message = message;
        }
    }

    public readonly struct CalibrationStateChangedEvent
    {
        public readonly CalibrationState State;
        public readonly bool IsFallbackMode;
        public readonly float DriftMeters;
        public readonly string Message;

        public CalibrationStateChangedEvent(CalibrationState state, bool isFallbackMode, float driftMeters, string message)
        {
            State = state;
            IsFallbackMode = isFallbackMode;
            DriftMeters = driftMeters;
            Message = message;
        }
    }

    public readonly struct ServerShotAckEvent
    {
        public readonly uint ShotSeq;
        public readonly ShotAckResult Result;
        public readonly ushort RemainingAmmo;

        public ServerShotAckEvent(uint shotSeq, ShotAckResult result, ushort remainingAmmo)
        {
            ShotSeq = shotSeq;
            Result = result;
            RemainingAmmo = remainingAmmo;
        }
    }

    public readonly struct ServerDamageEvent
    {
        public readonly byte ShooterSlot;
        public readonly byte TargetSlot;
        public readonly HitZone Zone;
        public readonly ushort Damage;
        public readonly ushort RemainingHp;
        public readonly ushort RemainingShield;
        public readonly bool Killed;

        public ServerDamageEvent(
            byte shooterSlot,
            byte targetSlot,
            HitZone zone,
            ushort damage,
            ushort remainingHp,
            ushort remainingShield,
            bool killed)
        {
            ShooterSlot = shooterSlot;
            TargetSlot = targetSlot;
            Zone = zone;
            Damage = damage;
            RemainingHp = remainingHp;
            RemainingShield = remainingShield;
            Killed = killed;
        }
    }

    public readonly struct ServerRespawnEvent
    {
        public readonly byte PlayerSlot;
        public readonly ushort SpawnProtectionMs;

        public ServerRespawnEvent(byte playerSlot, ushort spawnProtectionMs)
        {
            PlayerSlot = playerSlot;
            SpawnProtectionMs = spawnProtectionMs;
        }
    }

    public readonly struct MatchStateUpdatedEvent
    {
        public readonly MatchPhase Phase;
        public readonly ushort RemainingSeconds;
        public readonly byte PlayerCount;
        public readonly int LocalKills;
        public readonly int LocalDeaths;
        public readonly int WinningTeamOrSlot;

        public MatchStateUpdatedEvent(
            MatchPhase phase,
            ushort remainingSeconds,
            byte playerCount,
            int localKills,
            int localDeaths,
            int winningTeamOrSlot)
        {
            Phase = phase;
            RemainingSeconds = remainingSeconds;
            PlayerCount = playerCount;
            LocalKills = localKills;
            LocalDeaths = localDeaths;
            WinningTeamOrSlot = winningTeamOrSlot;
        }
    }

    public readonly struct TargetAttributionEvaluatedEvent
    {
        public readonly byte AssignedSlot;
        public readonly float Confidence;
        public readonly bool Ambiguous;

        public TargetAttributionEvaluatedEvent(byte assignedSlot, float confidence, bool ambiguous)
        {
            AssignedSlot = assignedSlot;
            Confidence = confidence;
            Ambiguous = ambiguous;
        }
    }
}
