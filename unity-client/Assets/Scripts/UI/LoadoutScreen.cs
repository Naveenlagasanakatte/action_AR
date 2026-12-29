using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    public sealed class LoadoutScreen : MonoBehaviour
    {
        [SerializeField] private Text summaryText;
        [SerializeField] private Text statusText;

        private EventBus _bus;
        private IEconomyGateway _gateway;

        public int ActiveSlot { get; private set; } = 1;
        public string SelectedWeaponId { get; private set; } = "pistol";
        public string SelectedTacticalId { get; private set; } = "emp_grenade";
        public string SelectedSkinId { get; private set; } = "default";

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
            Bootstrap.Services?.TryGet<IEconomyGateway>(out _gateway);
        }

        private void OnEnable()
        {
            _bus.Subscribe<LoadoutSavedEvent>(OnLoadoutSaved);
            RefreshSummary();
        }

        private void OnDisable()
        {
            _bus.Unsubscribe<LoadoutSavedEvent>(OnLoadoutSaved);
        }

        public void SelectWeapon(string weaponId) { SelectedWeaponId = weaponId; RefreshSummary(); }
        public void SelectTactical(string tacticalId) { SelectedTacticalId = tacticalId; RefreshSummary(); }
        public void SelectSkin(string skinId) { SelectedSkinId = skinId; RefreshSummary(); }

        public void OnClickSaveLoadout()
        {
            _gateway?.SaveLoadout(ActiveSlot, SelectedWeaponId, SelectedTacticalId, SelectedSkinId);
        }

        public void OnClickUnlockWeapon(string weaponId)
        {
            _gateway?.UnlockWeapon(weaponId);
        }

        private void OnLoadoutSaved(LoadoutSavedEvent evt)
        {
            if (statusText != null)
            {
                statusText.text = evt.Success ? "Loadout saved." : (evt.ErrorMessage ?? "Failed to save loadout.");
            }
            if (evt.Success)
            {
                SelectedWeaponId = evt.Loadout.WeaponId;
                SelectedTacticalId = evt.Loadout.TacticalItem;
                SelectedSkinId = evt.Loadout.SkinId;
                RefreshSummary();
            }
        }

        private void RefreshSummary()
        {
            if (summaryText != null)
            {
                summaryText.text = $"Primary: {SelectedWeaponId}\nTactical: {SelectedTacticalId}\nSkin: {SelectedSkinId}";
            }
        }
    }
}
