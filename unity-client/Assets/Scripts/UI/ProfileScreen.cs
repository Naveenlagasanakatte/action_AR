using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    public sealed class ProfileScreen : MonoBehaviour
    {
        [SerializeField] private Text usernameText;
        [SerializeField] private Text levelText;
        [SerializeField] private Text coinsText;
        [SerializeField] private Slider xpSlider;
        [SerializeField] private Text unlocksText;

        private EventBus _bus;
        private IEconomyGateway _gateway;

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
            Bootstrap.Services?.TryGet<IEconomyGateway>(out _gateway);
        }

        private void OnEnable()
        {
            _bus.Subscribe<ProfileUpdatedEvent>(OnProfileUpdated);
            _bus.Subscribe<LevelUpEvent>(OnLevelUp);
            _gateway?.RefreshProfile();
        }

        private void OnDisable()
        {
            _bus.Unsubscribe<ProfileUpdatedEvent>(OnProfileUpdated);
            _bus.Unsubscribe<LevelUpEvent>(OnLevelUp);
        }

        private void OnProfileUpdated(ProfileUpdatedEvent evt)
        {
            PlayerProfileData p = evt.Profile;
            if (usernameText != null) usernameText.text = p.Username;
            if (levelText != null) levelText.text = $"LV {p.Level}";
            if (coinsText != null) coinsText.text = $"{p.Coins} COINS";
            if (xpSlider != null)
            {
                xpSlider.value = p.XpForNext > 0 ? Mathf.Clamp01((float)p.XpIntoLevel / p.XpForNext) : 1f;
            }
            if (unlocksText != null)
            {
                int w = p.UnlockedWeapons != null ? p.UnlockedWeapons.Length : 0;
                int t = p.UnlockedTacticals != null ? p.UnlockedTacticals.Length : 0;
                int s = p.UnlockedSkins != null ? p.UnlockedSkins.Length : 0;
                unlocksText.text = $"Weapons: {w} | Tacticals: {t} | Skins: {s}";
            }
        }

        private void OnLevelUp(LevelUpEvent evt)
        {
            if (levelText != null) levelText.text = $"LV {evt.NewLevel}!";
        }
    }
}
