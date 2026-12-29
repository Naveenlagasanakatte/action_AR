using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    public sealed class PostMatchSummaryScreen : MonoBehaviour
    {
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private Text headerText;
        [SerializeField] private Text statsText;
        [SerializeField] private Text rewardsText;
        [SerializeField] private Text mvpText;

        private EventBus _bus;

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        private void OnEnable()
        {
            _bus.Subscribe<PostMatchSummaryReadyEvent>(OnSummaryReady);
        }

        private void OnDisable()
        {
            _bus.Unsubscribe<PostMatchSummaryReadyEvent>(OnSummaryReady);
        }

        private void OnSummaryReady(PostMatchSummaryReadyEvent evt)
        {
            if (panelRoot != null) panelRoot.SetActive(true);
            PostMatchSummaryData s = evt.Summary;
            if (headerText != null) headerText.text = $"{s.Mode.ToUpperInvariant()} — WINNER: {s.WinnerNameOrTeam}";
            if (statsText != null) statsText.text = $"K {s.Kills} / D {s.Deaths} / A {s.Assists} | Acc {s.AccuracyPct:F1}% | {s.DurationSeconds}s";
            if (rewardsText != null) rewardsText.text = $"+{s.XpEarned} XP   +{s.CoinsEarned} COINS   (LV {s.NewLevel})";
            if (mvpText != null) mvpText.text = string.IsNullOrEmpty(s.MvpDisplayName) ? string.Empty : $"MVP: {s.MvpDisplayName}";
        }
    }
}
