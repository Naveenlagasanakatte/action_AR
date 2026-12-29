using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    /// <summary>
    /// Multiplayer HUD overlay displaying authoritative server timer, score/kills/deaths,
    /// RTT latency, and server-confirmed shot/damage/respawn notifications.
    /// </summary>
    public sealed class MultiplayerHudOverlay : MonoBehaviour
    {
        [SerializeField] private Text timerText;
        [SerializeField] private Text scoreText;
        [SerializeField] private Text rttText;
        [SerializeField] private Text statusBannerText;

        private EventBus _bus;

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
        }

        private void OnEnable()
        {
            _bus.Subscribe<MatchStateUpdatedEvent>(OnMatchState);
            _bus.Subscribe<NetworkConnectionChangedEvent>(OnConnectionChanged);
            _bus.Subscribe<ServerShotAckEvent>(OnShotAck);
            _bus.Subscribe<ServerRespawnEvent>(OnRespawn);
        }

        private void OnDisable()
        {
            _bus.Unsubscribe<MatchStateUpdatedEvent>(OnMatchState);
            _bus.Unsubscribe<NetworkConnectionChangedEvent>(OnConnectionChanged);
            _bus.Unsubscribe<ServerShotAckEvent>(OnShotAck);
            _bus.Unsubscribe<ServerRespawnEvent>(OnRespawn);
        }

        private void OnMatchState(MatchStateUpdatedEvent evt)
        {
            if (timerText != null)
            {
                int mins = evt.RemainingSeconds / 60;
                int secs = evt.RemainingSeconds % 60;
                timerText.text = $"{mins:00}:{secs:00}";
            }
            if (scoreText != null)
            {
                scoreText.text = $"K {evt.LocalKills}  D {evt.LocalDeaths}";
            }
            if (statusBannerText != null && evt.Phase == MatchPhase.Ended)
            {
                statusBannerText.text = evt.WinningTeamOrSlot >= 0
                    ? $"MATCH ENDED — WINNER: {evt.WinningTeamOrSlot}"
                    : "MATCH ENDED — DRAW";
            }
        }

        private void OnConnectionChanged(NetworkConnectionChangedEvent evt)
        {
            if (rttText != null)
            {
                rttText.text = evt.State == NetworkConnectionState.Connected
                    ? $"{evt.RttMs} ms"
                    : evt.State.ToString().ToUpperInvariant();
            }
        }

        private void OnShotAck(ServerShotAckEvent evt)
        {
            if (statusBannerText != null && evt.Result == ShotAckResult.FriendlyFire)
            {
                statusBannerText.text = "FRIENDLY FIRE BLOCKED";
            }
        }

        private void OnRespawn(ServerRespawnEvent evt)
        {
            if (statusBannerText != null)
            {
                statusBannerText.text = $"PLAYER {evt.PlayerSlot} RESPAWNED";
            }
        }
    }
}
