using LightWars.Core;

namespace LightWars.Combat
{
    public sealed class WeaponLoadout
    {
        private readonly EventBus _eventBus;
        public WeaponDefinition CurrentWeapon { get; private set; }

        public WeaponLoadout(EventBus eventBus)
        {
            _eventBus = eventBus;
        }

        public void Equip(WeaponDefinition weapon)
        {
            if (weapon == null) return;
            CurrentWeapon = weapon;
            _eventBus?.Publish(new WeaponEquippedEvent(weapon.WeaponId, weapon.DisplayName));
        }
    }
}
