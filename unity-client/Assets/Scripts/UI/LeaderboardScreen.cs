using System.Text;
using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    public sealed class LeaderboardScreen : MonoBehaviour
    {
        [SerializeField] private Text titleText;
        [SerializeField] private Text rowsText;

        private EventBus _bus;
        private IEconomyGateway _gateway;
        private string _activeBoard = "global";

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
            Bootstrap.Services?.TryGet<IEconomyGateway>(out _gateway);
        }

        private void OnEnable()
        {
            _bus.Subscribe<LeaderboardUpdatedEvent>(OnLeaderboardUpdated);
            SelectBoard(_activeBoard);
        }

        private void OnDisable()
        {
            _bus.Unsubscribe<LeaderboardUpdatedEvent>(OnLeaderboardUpdated);
        }

        public void SelectBoard(string boardType)
        {
            _activeBoard = boardType;
            if (titleText != null) titleText.text = $"{boardType.ToUpperInvariant()} LEADERBOARD";
            if (rowsText != null) rowsText.text = "Loading...";
            _gateway?.FetchLeaderboard(boardType, 20, 0);
        }

        private void OnLeaderboardUpdated(LeaderboardUpdatedEvent evt)
        {
            if (evt.BoardType != _activeBoard || rowsText == null) return;
            if (evt.Entries == null || evt.Entries.Length == 0)
            {
                rowsText.text = "No entries yet.";
                return;
            }
            var sb = new StringBuilder(256);
            for (int i = 0; i < evt.Entries.Length; i++)
            {
                LeaderboardEntryData e = evt.Entries[i];
                sb.AppendLine($"#{e.Rank}  {e.DisplayName}  —  {e.Score}");
            }
            rowsText.text = sb.ToString();
        }
    }
}
