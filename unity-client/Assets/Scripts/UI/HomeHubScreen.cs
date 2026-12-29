using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    public sealed class HomeHubScreen : MonoBehaviour
    {
        [SerializeField] private Text playerSummaryText;
        [SerializeField] private Slider xpBar;
        [SerializeField] private Text rewardBadgeText;

        private EventBus _bus;
        private INavigationService _nav;
        private IEconomyGateway _economy;

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
            Bootstrap.Services?.TryGet<INavigationService>(out _nav);
            Bootstrap.Services?.TryGet<IEconomyGateway>(out _economy);
        }

        private void OnEnable()
        {
            _bus.Subscribe<ProfileUpdatedEvent>(OnProfileUpdated);
            _economy?.RefreshProfile();
        }

        private void OnDisable()
        {
            _bus.Unsubscribe<ProfileUpdatedEvent>(OnProfileUpdated);
        }

        public void OnClickSolo() => _nav?.NavigateTo(ScreenId.ModeSelection);
        public void OnClickMultiplayer() => _nav?.NavigateTo(ScreenId.Lobby);
        public void OnClickLoadout() => _nav?.NavigateTo(ScreenId.Loadout);
        public void OnClickInventory() => _nav?.NavigateTo(ScreenId.Inventory);
        public void OnClickLeaderboard() => _nav?.NavigateTo(ScreenId.Leaderboard);
        public void OnClickProfile() => _nav?.NavigateTo(ScreenId.Profile);
        public void OnClickShop() => _nav?.NavigateTo(ScreenId.Shop);
        public void OnClickSettings() => _nav?.NavigateTo(ScreenId.Settings);

        private void OnProfileUpdated(ProfileUpdatedEvent evt)
        {
            PlayerProfileData p = evt.Profile;
            if (playerSummaryText != null)
            {
                playerSummaryText.text = $"{p.Username}  •  LV {p.Level}  •  {p.Coins} COINS";
            }
            if (xpBar != null)
            {
                xpBar.value = p.XpForNext > 0 ? Mathf.Clamp01((float)p.XpIntoLevel / p.XpForNext) : 1f;
            }
            if (rewardBadgeText != null)
            {
                rewardBadgeText.gameObject.SetActive(p.PendingRewardsCount > 0);
                rewardBadgeText.text = p.PendingRewardsCount.ToString();
            }
        }
    }
}
