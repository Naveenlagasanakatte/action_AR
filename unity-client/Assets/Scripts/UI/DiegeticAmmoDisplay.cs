using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    /// <summary>
    /// World-Space diegetic ammo readout mounted on the blaster viewmodel.
    /// Excluded from HudAreaBudget screen-chrome coverage.
    /// </summary>
    public sealed class DiegeticAmmoDisplay : MonoBehaviour
    {
        [SerializeField] private Text ammoLabel;
        private EventBus _eventBus;

        private void OnEnable()
        {
            if (Bootstrap.Services != null && Bootstrap.Services.TryGet(out _eventBus))
            {
                _eventBus.Subscribe<AmmoChangedEvent>(OnAmmoChanged);
            }
        }

        private void OnDisable()
        {
            _eventBus?.Unsubscribe<AmmoChangedEvent>(OnAmmoChanged);
        }

        private void OnAmmoChanged(AmmoChangedEvent evt)
        {
            if (ammoLabel != null)
            {
                ammoLabel.text = evt.CurrentAmmo.ToString("D2");
            }
        }
    }
}
