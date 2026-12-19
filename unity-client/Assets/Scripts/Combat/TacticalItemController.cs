using System;
using LightWars.Core;

namespace LightWars.Combat
{
    /// <summary>
    /// Pure C# tactical item cooldown & charge controller for both Solo and Multiplayer.
    /// In Multiplayer, server TacticalActivatedEvent overrides/reconciles authoritative cooldown and result.
    /// </summary>
    public sealed class TacticalItemController
    {
        private readonly ITimeSource _time;
        private readonly EventBus _bus;
        private readonly bool _isMultiplayer;
        private readonly Action<TacticalItemType> _networkSender;

        public TacticalItemType EquippedItem { get; private set; } = TacticalItemType.EmpGrenade;
        public int ChargesRemaining { get; private set; } = 3;
        public float CooldownDurationSec { get; private set; } = 12f;
        public double ReadyAtTimeSec { get; private set; }

        public TacticalItemController(
            ITimeSource time,
            EventBus bus,
            bool isMultiplayer = false,
            Action<TacticalItemType> networkSender = null)
        {
            _time = time ?? throw new ArgumentNullException(nameof(time));
            _bus = bus;
            _isMultiplayer = isMultiplayer;
            _networkSender = networkSender;
        }

        public void Configure(TacticalItemType item, int charges, float cooldownSeconds)
        {
            EquippedItem = item;
            ChargesRemaining = Math.Max(0, charges);
            CooldownDurationSec = Math.Max(1f, cooldownSeconds);
            ReadyAtTimeSec = 0;
        }

        public float RemainingCooldownSeconds()
        {
            double rem = ReadyAtTimeSec - _time.NowSeconds;
            return rem > 0 ? (float)rem : 0f;
        }

        public bool TryActivate()
        {
            double now = _time.NowSeconds;
            if (ChargesRemaining <= 0)
            {
                _bus?.Publish(new TacticalActivatedEvent(0, EquippedItem, TacticalUseResult.NoCharge, 0f, 0));
                return false;
            }
            if (now < ReadyAtTimeSec)
            {
                _bus?.Publish(new TacticalActivatedEvent(0, EquippedItem, TacticalUseResult.Cooldown, RemainingCooldownSeconds(), 0));
                return false;
            }

            if (_isMultiplayer)
            {
                // Optimistic request to server; authoritative result arrives via Server TacticalActivatedEvent.
                _networkSender?.Invoke(EquippedItem);
                return true;
            }

            // Solo mode resolves locally.
            ChargesRemaining--;
            ReadyAtTimeSec = now + CooldownDurationSec;
            ushort mag = EquippedItem switch
            {
                TacticalItemType.EmpGrenade => 35,
                TacticalItemType.Rocket => 75,
                TacticalItemType.ShieldBoost => 50,
                _ => 0
            };
            _bus?.Publish(new TacticalActivatedEvent(0, EquippedItem, TacticalUseResult.Activated, CooldownDurationSec, mag));
            return true;
        }

        public void ApplyServerConfirmation(in TacticalActivatedEvent serverEvt)
        {
            if (serverEvt.Result == TacticalUseResult.Activated)
            {
                if (ChargesRemaining > 0) ChargesRemaining--;
                ReadyAtTimeSec = _time.NowSeconds + serverEvt.CooldownSeconds;
            }
            else if (serverEvt.Result == TacticalUseResult.Cooldown)
            {
                ReadyAtTimeSec = _time.NowSeconds + serverEvt.CooldownSeconds;
            }
        }
    }
}
