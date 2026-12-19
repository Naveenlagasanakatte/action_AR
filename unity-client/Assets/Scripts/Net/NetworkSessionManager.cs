using LightWars.Core;

namespace LightWars.Net
{
    /// <summary>
    /// Holds the active match-server UDP session state, slot assignment, and weapon table hash.
    /// </summary>
    public sealed class NetworkSessionManager
    {
        public ulong SessionId { get; private set; }
        public byte LocalPlayerSlot { get; private set; }
        public byte LocalTeam { get; private set; }
        public uint WeaponTableHash { get; private set; }
        public MultiplayerGameMode Mode { get; private set; }
        public string MatchId { get; private set; }
        public string Ticket { get; private set; }
        public bool IsSessionActive => SessionId != 0;

        public void BeginSessionAttempt(string matchId, string ticket, MultiplayerGameMode mode)
        {
            MatchId = matchId;
            Ticket = ticket;
            Mode = mode;
            SessionId = 0;
            LocalPlayerSlot = 0;
            LocalTeam = 0;
            WeaponTableHash = 0;
        }

        public void OnWelcome(in ProtoWelcome welcome)
        {
            SessionId = welcome.SessionId;
            LocalPlayerSlot = welcome.PlayerSlot;
            LocalTeam = welcome.Team;
            WeaponTableHash = welcome.WeaponTableHash;
        }

        public void Invalidate()
        {
            SessionId = 0;
            LocalPlayerSlot = 0;
            LocalTeam = 0;
            WeaponTableHash = 0;
        }

        public void ClearAll()
        {
            Invalidate();
            MatchId = null;
            Ticket = null;
        }
    }
}
