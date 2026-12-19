using System;
using LightWars.Core;
using Unity.Profiling;
using UnityEngine;

namespace LightWars.Combat
{
    public enum FireState
    {
        Idle = 0,
        Cooldown = 1,
        Reloading = 2,
        Empty = 3,
        Locked = 4
    }

    /// <summary>
    /// Deterministic fire/reload state machine driven by an injected ITimeSource.
    /// Guarantees: no drift, at most 1 shot per Tick, no burst catch-up after frame hitches,
    /// and optimistic event dispatch in the trigger frame.
    /// </summary>
    public sealed class FireController
    {
        public static readonly ProfilerMarker TickMarker = new ProfilerMarker("LightWars.FireController.Tick");

        private readonly ITimeSource _time;
        private readonly EventBus _eventBus;
        private readonly IShotSink _shotSink;

        private WeaponDefinition _weapon;
        private double _nextAllowedShotTime;
        private double _reloadEndTime;
        private double _lastTickTime;
        private bool _prevTriggerHeld;
        private int _frameCounter;

        public FireState State { get; private set; } = FireState.Idle;
        public int CurrentAmmo { get; private set; }
        public float CurrentSpreadDeg { get; private set; }

        public FireController(ITimeSource time, EventBus eventBus, IShotSink shotSink)
        {
            _time = time ?? throw new ArgumentNullException(nameof(time));
            _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
            _shotSink = shotSink ?? new NoOpShotSink();
            _lastTickTime = _time.NowSeconds;
        }

        public void EquipWeapon(WeaponDefinition weapon)
        {
            _weapon = weapon ?? throw new ArgumentNullException(nameof(weapon));
            CurrentAmmo = weapon.MagSize;
            CurrentSpreadDeg = weapon.SpreadBaseDeg;
            _nextAllowedShotTime = _time.NowSeconds;
            _reloadEndTime = 0;

            if (State != FireState.Locked)
            {
                State = CurrentAmmo > 0 ? FireState.Idle : FireState.Empty;
            }

            _eventBus.Publish(new AmmoChangedEvent(_weapon.WeaponId, CurrentAmmo, _weapon.MagSize));
            _eventBus.Publish(new SpreadChangedEvent(CurrentSpreadDeg));
        }

        public void SetLocked(bool locked)
        {
            if (locked)
            {
                State = FireState.Locked;
            }
            else if (State == FireState.Locked)
            {
                State = CurrentAmmo > 0 ? FireState.Idle : FireState.Empty;
            }
            _eventBus.Publish(new MatchLockChangedEvent(locked));
        }

        public bool TryStartReload()
        {
            if (_weapon == null || State == FireState.Locked || State == FireState.Reloading) return false;
            if (CurrentAmmo >= _weapon.MagSize) return false;

            State = FireState.Reloading;
            double durationSec = _weapon.ReloadMs / 1000.0;
            _reloadEndTime = _time.NowSeconds + durationSec;
            _eventBus.Publish(new ReloadStartedEvent(_weapon.WeaponId, (float)durationSec));
            return true;
        }

        public void Tick(bool triggerHeld, Pose muzzlePose, Ray aimRay)
        {
            using (TickMarker.Auto())
            {
                if (_weapon == null)
                {
                    _prevTriggerHeld = triggerHeld;
                    return;
                }

                double now = _time.NowSeconds;
                float dt = (float)Math.Max(0.0, now - _lastTickTime);
                _lastTickTime = now;
                _frameCounter++;

                // Spread recovery
                if (CurrentSpreadDeg > _weapon.SpreadBaseDeg && dt > 0f)
                {
                    float nextSpread = Math.Max(_weapon.SpreadBaseDeg, CurrentSpreadDeg - _weapon.SpreadRecoveryDegPerSec * dt);
                    if (Math.Abs(nextSpread - CurrentSpreadDeg) > 1e-4f)
                    {
                        CurrentSpreadDeg = nextSpread;
                        _eventBus.Publish(new SpreadChangedEvent(CurrentSpreadDeg));
                    }
                }

                if (State == FireState.Locked)
                {
                    _prevTriggerHeld = triggerHeld;
                    return;
                }

                // Complete reload at exact reloadMs boundary
                if (State == FireState.Reloading)
                {
                    if (now >= _reloadEndTime)
                    {
                        CurrentAmmo = _weapon.MagSize;
                        State = FireState.Idle;
                        _eventBus.Publish(new ReloadFinishedEvent(_weapon.WeaponId, CurrentAmmo));
                        _eventBus.Publish(new AmmoChangedEvent(_weapon.WeaponId, CurrentAmmo, _weapon.MagSize));
                    }
                    else if (!(_weapon.ReloadCancelable && triggerHeld && !_prevTriggerHeld && CurrentAmmo > 0))
                    {
                        _prevTriggerHeld = triggerHeld;
                        return;
                    }
                    else
                    {
                        // Canceled reload with remaining ammo
                        State = FireState.Idle;
                    }
                }

                if (State == FireState.Cooldown && now >= _nextAllowedShotTime)
                {
                    State = CurrentAmmo > 0 ? FireState.Idle : FireState.Empty;
                }

                bool triggerJustPressed = triggerHeld && !_prevTriggerHeld;
                bool wantsFire = _weapon.FireMode == FireMode.Auto ? triggerHeld : triggerJustPressed;
                _prevTriggerHeld = triggerHeld;

                if (!wantsFire) return;

                if (CurrentAmmo <= 0)
                {
                    if (triggerJustPressed)
                    {
                        _eventBus.Publish(new DryFireEvent(_weapon.WeaponId));
                        if (_weapon.AutoReloadOnEmpty) TryStartReload();
                    }
                    return;
                }

                if (now < _nextAllowedShotTime) return;

                // Fire at most ONE shot per Tick; schedule from previous shot time if within 1 interval,
                // otherwise reset to now (prevents burst catch-up after a 500 ms frame hitch).
                double intervalSec = _weapon.FireRateMs / 1000.0;
                if (now - _nextAllowedShotTime > intervalSec)
                {
                    _nextAllowedShotTime = now + intervalSec;
                }
                else
                {
                    _nextAllowedShotTime += intervalSec;
                }

                CurrentAmmo--;
                CurrentSpreadDeg = Math.Min(_weapon.SpreadMaxDeg, CurrentSpreadDeg + _weapon.SpreadPerShotDeg);
                State = CurrentAmmo > 0 ? FireState.Cooldown : FireState.Empty;

                var shotEvt = new ShotFiredEvent(_weapon.WeaponId, muzzlePose, aimRay, _frameCounter, now);
                _eventBus.Publish(in shotEvt);
                _eventBus.Publish(new AmmoChangedEvent(_weapon.WeaponId, CurrentAmmo, _weapon.MagSize));
                _eventBus.Publish(new SpreadChangedEvent(CurrentSpreadDeg));
                _shotSink.SubmitShot(in shotEvt);

                if (CurrentAmmo == 0 && _weapon.AutoReloadOnEmpty)
                {
                    TryStartReload();
                }
            }
        }
    }
}
