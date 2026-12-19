using System;
using LightWars.Core;

namespace LightWars.Meta
{
    /// <summary>
    /// Validates lobby invariants (room code format, host-only start, >=2 players, all ready)
    /// before forwarding actions to <see cref="ILobbyGateway"/>.
    /// </summary>
    public sealed class LobbyController
    {
        private const string AllowedAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

        private readonly ILobbyGateway _gateway;
        private readonly EventBus _bus;

        public LobbyController(ILobbyGateway gateway, EventBus bus)
        {
            _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
            _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        }

        public static bool IsValidRoomCode(string raw, out string normalized)
        {
            normalized = string.Empty;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            char[] chars = new char[6];
            int idx = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = char.ToUpperInvariant(raw[i]);
                if (c == '-' || c == ' ') continue;
                if (idx >= 6 || AllowedAlphabet.IndexOf(c) < 0) return false;
                chars[idx++] = c;
            }
            if (idx != 6) return false;
            normalized = new string(chars);
            return true;
        }

        public static string FormatDisplayCode(string code)
        {
            if (string.IsNullOrEmpty(code) || code.Length != 6) return code ?? string.Empty;
            return $"{code.Substring(0, 3)}-{code.Substring(3, 3)}";
        }

        public static bool CanStartMatch(in RoomInfo room, string localUserId, out string reason)
        {
            if (string.IsNullOrEmpty(room.Code))
            {
                reason = "No active room.";
                return false;
            }
            if (room.HostId != localUserId)
            {
                reason = "Only the host can start the match.";
                return false;
            }
            if (room.Players == null || room.Players.Length < 2)
            {
                reason = "At least 2 players are required.";
                return false;
            }
            for (int i = 0; i < room.Players.Length; i++)
            {
                if (!room.Players[i].Ready)
                {
                    reason = $"{room.Players[i].DisplayName} is not ready.";
                    return false;
                }
            }
            reason = string.Empty;
            return true;
        }

        public void RequestJoin(string rawCode)
        {
            if (!IsValidRoomCode(rawCode, out string normalized))
            {
                _bus.Publish(new LobbyErrorEvent("invalid_room_code", "Enter a valid 6-character room code (e.g. K9X-4P2)."));
                return;
            }
            _gateway.JoinRoom(normalized);
        }

        public void RequestCreate(MultiplayerGameMode mode)
        {
            _gateway.CreateRoom(mode);
        }

        public void RequestReady(bool ready)
        {
            _gateway.SetReady(ready);
        }

        public void RequestLeave()
        {
            _gateway.LeaveRoom();
        }

        public void RequestStart(string localUserId)
        {
            RoomInfo room = _gateway.CurrentRoom;
            if (!CanStartMatch(room, localUserId, out string reason))
            {
                _bus.Publish(new LobbyErrorEvent("start_blocked", reason));
                return;
            }
            _gateway.StartMatch();
        }
    }
}
