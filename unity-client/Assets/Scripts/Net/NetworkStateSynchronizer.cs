using System;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Net
{
    /// <summary>
    /// Maintains authoritative server state snapshots (HP, shield, ammo, kills, match phase)
    /// and smooths/interpolates remote player poses in the shared AR coordinate frame.
    /// Never grants client authority over health, damage, or score.
    /// </summary>
    public sealed class NetworkStateSynchronizer : IRemotePlayerPoseSource
    {
        public const int MaxPlayers = 8;

        private struct RemoteInterpTarget
        {
            public Vector3 PrevPos;
            public Vector3 TargetPos;
            public float PrevYaw;
            public float TargetYaw;
            public float PrevPitch;
            public float TargetPitch;
            public double LastPacketSec;
            public bool HasTarget;
        }

        private readonly MatchPlayerState[] _players = new MatchPlayerState[MaxPlayers];
        private readonly RemoteInterpTarget[] _interp = new RemoteInterpTarget[MaxPlayers];
        private readonly NetworkSessionManager _session;
        private readonly NetworkEventDispatcher _dispatcher;

        public MatchPhase CurrentPhase { get; private set; } = MatchPhase.Lobby;
        public ushort RemainingSeconds { get; private set; }
        public byte PlayerCount { get; private set; }
        public int AuthoritativeWinnerSlotOrTeam { get; private set; } = -1;
        public float InterpolationSpeed { get; set; } = 15f;

        public byte LocalPlayerSlot => _session.LocalPlayerSlot;
        public byte LocalPlayerTeam => _session.LocalTeam;
        public MultiplayerGameMode CurrentMode => _session.Mode;

        public NetworkStateSynchronizer(NetworkSessionManager session, NetworkEventDispatcher dispatcher)
        {
            _session = session;
            _dispatcher = dispatcher;
        }

        public void Reset()
        {
            Array.Clear(_players, 0, MaxPlayers);
            Array.Clear(_interp, 0, MaxPlayers);
            CurrentPhase = MatchPhase.Lobby;
            RemainingSeconds = 0;
            PlayerCount = 0;
            AuthoritativeWinnerSlotOrTeam = -1;
        }

        public void SeedRosterFromRoom(in RoomInfo room)
        {
            if (room.Players == null) return;
            for (int i = 0; i < room.Players.Length && i < MaxPlayers; i++)
            {
                byte slot = (byte)(i + 1);
                _players[i].Slot = slot;
                _players[i].UserId = room.Players[i].UserId;
                _players[i].DisplayName = room.Players[i].DisplayName;
                _players[i].Team = room.Players[i].Team;
                _players[i].Alive = true;
            }
        }

        public void ApplyRemotePlayerState(byte slot, in ProtoPlayerState state, double nowSec)
        {
            using (PerfMarkers.NetApply.Auto())
            {
                int idx = FindOrAllocateSlot(slot);
                if (idx < 0) return;

                Vector3 decodedPos = NetworkMessageSerializer.DequantizeCm(state.PosX, state.PosY, state.PosZ);
                float yaw = NetworkMessageSerializer.DequantizeAngleDeg(state.Yaw);
                float pitch = NetworkMessageSerializer.DequantizeAngleDeg(state.Pitch);

                ref RemoteInterpTarget t = ref _interp[idx];
                if (!t.HasTarget)
                {
                    t.PrevPos = decodedPos;
                    t.TargetPos = decodedPos;
                    t.PrevYaw = yaw;
                    t.TargetYaw = yaw;
                    t.PrevPitch = pitch;
                    t.TargetPitch = pitch;
                    t.HasTarget = true;
                    _players[idx].SharedPosition = decodedPos;
                    _players[idx].YawDegrees = yaw;
                    _players[idx].PitchDegrees = pitch;
                }
                else
                {
                    t.PrevPos = _players[idx].SharedPosition;
                    t.TargetPos = decodedPos;
                    t.PrevYaw = _players[idx].YawDegrees;
                    t.TargetYaw = yaw;
                    t.PrevPitch = _players[idx].PitchDegrees;
                    t.TargetPitch = pitch;
                }

                t.LastPacketSec = nowSec;
                _players[idx].IsAiming = (state.Flags & 0x01) != 0;
                _players[idx].IsReloading = (state.Flags & 0x02) != 0;
                _players[idx].LastUpdateTimeSec = nowSec;
            }
        }

        public void ApplyDamageEvent(in ProtoDamageEvent dmg)
        {
            using (PerfMarkers.NetApply.Auto())
            {
                int idx = FindSlot(dmg.TargetId);
                if (idx >= 0)
                {
                    _players[idx].Hp = dmg.RemainingHp;
                    _players[idx].Shield = dmg.RemainingShield;
                    _players[idx].Alive = dmg.Killed == 0;
                    if (dmg.Killed != 0)
                    {
                        _players[idx].Deaths++;
                    }
                }
                _dispatcher.DispatchDamage(dmg, _session.LocalPlayerSlot);
            }
        }

        public void ApplyRespawn(in ProtoRespawn respawn)
        {
            using (PerfMarkers.NetApply.Auto())
            {
                int idx = FindSlot(respawn.PlayerId);
                if (idx >= 0)
                {
                    _players[idx].Alive = true;
                }
                _dispatcher.DispatchRespawn(respawn, _session.LocalPlayerSlot);
            }
        }

        public void ApplyMatchState(in ProtoMatchState state, double nowSec)
        {
            using (PerfMarkers.NetApply.Auto())
            {
                CurrentPhase = (MatchPhase)state.Phase;
                RemainingSeconds = state.RemainingSec;
                PlayerCount = state.PlayerCount;

                int localKills = 0;
                int localDeaths = 0;

                for (int i = 0; i < state.PlayerCount && i < MaxPlayers; i++)
                {
                    ProtoMatchPlayerSnap snap = state.Players[i];
                    int idx = FindOrAllocateSlot(snap.Slot);
                    if (idx < 0) continue;

                    _players[idx].Slot = snap.Slot;
                    _players[idx].Hp = snap.Hp;
                    _players[idx].Shield = snap.Shield;
                    _players[idx].Ammo = snap.Ammo;
                    _players[idx].Kills = snap.Kills;
                    _players[idx].Alive = snap.Alive != 0;
                    _players[idx].LastUpdateTimeSec = nowSec;

                    if (snap.Slot == _session.LocalPlayerSlot)
                    {
                        localKills = snap.Kills;
                        localDeaths = _players[idx].Deaths;
                    }
                }

                AuthoritativeWinnerSlotOrTeam = ComputeWinnerFromAuthoritativeState();
                _dispatcher.DispatchMatchState(
                    CurrentPhase,
                    RemainingSeconds,
                    PlayerCount,
                    localKills,
                    localDeaths,
                    AuthoritativeWinnerSlotOrTeam);
            }
        }

        public void TickInterpolation(float deltaTime)
        {
            float alpha = Mathf.Clamp01(deltaTime * InterpolationSpeed);
            for (int i = 0; i < MaxPlayers; i++)
            {
                if (_players[i].Slot == 0 || _players[i].Slot == _session.LocalPlayerSlot) continue;
                if (!_interp[i].HasTarget) continue;

                _players[i].SharedPosition = Vector3.Lerp(_players[i].SharedPosition, _interp[i].TargetPos, alpha);
                _players[i].YawDegrees = Mathf.LerpAngle(_players[i].YawDegrees, _interp[i].TargetYaw, alpha);
                _players[i].PitchDegrees = Mathf.LerpAngle(_players[i].PitchDegrees, _interp[i].TargetPitch, alpha);
            }
        }

        public int GetActivePlayers(MatchPlayerState[] buffer)
        {
            if (buffer == null) return 0;
            int count = 0;
            for (int i = 0; i < MaxPlayers && count < buffer.Length; i++)
            {
                if (_players[i].Slot != 0)
                {
                    buffer[count++] = _players[i];
                }
            }
            return count;
        }

        public bool TryGetPlayerBySlot(byte slot, out MatchPlayerState player)
        {
            int idx = FindSlot(slot);
            if (idx >= 0)
            {
                player = _players[idx];
                return true;
            }
            player = default;
            return false;
        }

        private int FindSlot(byte slot)
        {
            if (slot == 0) return -1;
            for (int i = 0; i < MaxPlayers; i++)
            {
                if (_players[i].Slot == slot) return i;
            }
            return -1;
        }

        private int FindOrAllocateSlot(byte slot)
        {
            if (slot == 0) return -1;
            int existing = FindSlot(slot);
            if (existing >= 0) return existing;

            for (int i = 0; i < MaxPlayers; i++)
            {
                if (_players[i].Slot == 0)
                {
                    _players[i].Slot = slot;
                    _players[i].Alive = true;
                    return i;
                }
            }
            return -1;
        }

        private int ComputeWinnerFromAuthoritativeState()
        {
            if (CurrentMode == MultiplayerGameMode.Teams)
            {
                int team0Kills = 0;
                int team1Kills = 0;
                for (int i = 0; i < MaxPlayers; i++)
                {
                    if (_players[i].Slot == 0) continue;
                    if (_players[i].Team == 0) team0Kills += _players[i].Kills;
                    else team1Kills += _players[i].Kills;
                }
                if (team0Kills == team1Kills) return -1;
                return team0Kills > team1Kills ? 0 : 1;
            }

            int bestSlot = -1;
            int bestKills = -1;
            for (int i = 0; i < MaxPlayers; i++)
            {
                if (_players[i].Slot == 0) continue;
                if (_players[i].Kills > bestKills)
                {
                    bestKills = _players[i].Kills;
                    bestSlot = _players[i].Slot;
                }
            }
            return bestSlot;
        }
    }
}
