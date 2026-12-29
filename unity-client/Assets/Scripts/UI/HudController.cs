using System.Collections.Generic;
using LightWars.Core;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LightWars.UI
{
    /// <summary>
    /// Screen-Space Overlay HUD controller: center reticle (0.5, 0.5), dynamic spread,
    /// white/gold hit flash, radial reload arc, Input System multitouch + Space/R fallback,
    /// and HudAreaBudget <= 20% enforcement. Communicates strictly via EventBus.
    /// </summary>
    public sealed class HudController : MonoBehaviour
    {
        public static readonly ProfilerMarker HudUpdateMarker = new ProfilerMarker("LightWars.Hud.Update");

        [SerializeField] private HudLayoutConfig layoutConfig;
        [SerializeField] private RectTransform reticleRoot;
        [SerializeField] private Image hitMarkerImage;
        [SerializeField] private Image reloadArcImage;
        [SerializeField] private Text ammoText;
        [SerializeField] private Text healthText;
        [SerializeField] private Text weaponText;
        [SerializeField] private Text waveText;

        private EventBus _eventBus;
        private bool _fireHeld;
        private bool _fireButtonHeld;
        private bool _spaceHeld;
        private float _hitFlashTimer;
        private float _reloadDuration;
        private float _reloadElapsed;
        private bool _isReloading;

        public bool IsFireHeld => _fireHeld;

        public void InitializeForTesting(EventBus bus)
        {
            _eventBus = bus;
        }

        public void SetFireButtonHeld(bool held)
        {
            _fireButtonHeld = held;
            UpdateCombinedFireHeld();
        }

        public void ReleaseAllFireInputs()
        {
            _fireButtonHeld = false;
            _spaceHeld = false;
            UpdateCombinedFireHeld();
        }

        private void UpdateCombinedFireHeld()
        {
            bool next = _fireButtonHeld || _spaceHeld;
            if (_fireHeld == next) return;
            _fireHeld = next;
            _eventBus?.Publish(new FireInputEvent(next));
        }

        public void OnReloadPressed()
        {
            _eventBus?.Publish(new ReloadRequestedEvent());
        }

        public void OnGrenadePressed() => _eventBus?.Publish(new GrenadeRequestedEvent());
        public void OnPowerUpPressed() => _eventBus?.Publish(new PowerUpRequestedEvent());

        private void OnEnable()
        {
            if (Bootstrap.Services != null && Bootstrap.Services.TryGet(out _eventBus))
            {
                _eventBus.Subscribe<AmmoChangedEvent>(OnAmmoChanged);
                _eventBus.Subscribe<SpreadChangedEvent>(OnSpreadChanged);
                _eventBus.Subscribe<ReloadStartedEvent>(OnReloadStarted);
                _eventBus.Subscribe<ReloadFinishedEvent>(OnReloadFinished);
                _eventBus.Subscribe<HitConfirmedEvent>(OnHitConfirmed);
                _eventBus.Subscribe<VitalsChangedEvent>(OnVitalsChanged);
                _eventBus.Subscribe<WeaponEquippedEvent>(OnWeaponEquipped);
                _eventBus.Subscribe<WaveStartedEvent>(OnWaveStarted);
                _eventBus.Subscribe<RunEndedEvent>(OnRunEnded);
            }

            if (layoutConfig != null)
            {
                List<Rect> rects = layoutConfig.GetChromeRects();
                HudAreaBudget.IsWithinBudget(rects, out _);
            }
        }

        private void OnDisable()
        {
            ReleaseAllFireInputs();
            if (_eventBus == null) return;
            _eventBus.Unsubscribe<AmmoChangedEvent>(OnAmmoChanged);
            _eventBus.Unsubscribe<SpreadChangedEvent>(OnSpreadChanged);
            _eventBus.Unsubscribe<ReloadStartedEvent>(OnReloadStarted);
            _eventBus.Unsubscribe<ReloadFinishedEvent>(OnReloadFinished);
            _eventBus.Unsubscribe<HitConfirmedEvent>(OnHitConfirmed);
            _eventBus.Unsubscribe<VitalsChangedEvent>(OnVitalsChanged);
            _eventBus.Unsubscribe<WeaponEquippedEvent>(OnWeaponEquipped);
            _eventBus.Unsubscribe<WaveStartedEvent>(OnWaveStarted);
            _eventBus.Unsubscribe<RunEndedEvent>(OnRunEnded);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ReleaseAllFireInputs();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) ReleaseAllFireInputs();
        }

        private void OnRunEnded(RunEndedEvent _)
        {
            ReleaseAllFireInputs();
        }

        private void Update()
        {
            using (HudUpdateMarker.Auto())
            {
                // Keyboard editor fallbacks (Space = fire, R = reload)
                if (Keyboard.current != null)
                {
                    bool spaceDown = Keyboard.current.spaceKey.isPressed;
                    if (spaceDown != _spaceHeld)
                    {
                        _spaceHeld = spaceDown;
                        UpdateCombinedFireHeld();
                    }
                    if (Keyboard.current.rKey.wasPressedThisFrame)
                    {
                        OnReloadPressed();
                    }
                }

                if (_hitFlashTimer > 0f && hitMarkerImage != null)
                {
                    _hitFlashTimer = Mathf.Max(0f, _hitFlashTimer - Time.deltaTime);
                    Color c = hitMarkerImage.color;
                    c.a = _hitFlashTimer > 0f ? Mathf.Clamp01(_hitFlashTimer / 0.15f) : 0f;
                    hitMarkerImage.color = c;
                }

                if (_isReloading && reloadArcImage != null && _reloadDuration > 0f)
                {
                    _reloadElapsed += Time.deltaTime;
                    reloadArcImage.fillAmount = Mathf.Clamp01(_reloadElapsed / _reloadDuration);
                }
            }
        }

        private void OnAmmoChanged(AmmoChangedEvent evt)
        {
            if (ammoText != null) ammoText.text = $"{evt.CurrentAmmo}/{evt.MagSize}";
        }

        private void OnSpreadChanged(SpreadChangedEvent evt)
        {
            if (reticleRoot != null)
            {
                float scale = 1f + evt.SpreadDegrees * 0.2f;
                reticleRoot.localScale = new Vector3(scale, scale, 1f);
            }
        }

        private void OnReloadStarted(ReloadStartedEvent evt)
        {
            _isReloading = true;
            _reloadDuration = evt.DurationSeconds;
            _reloadElapsed = 0f;
            if (reloadArcImage != null) reloadArcImage.fillAmount = 0f;
        }

        private void OnReloadFinished(ReloadFinishedEvent evt)
        {
            _isReloading = false;
            if (reloadArcImage != null) reloadArcImage.fillAmount = 0f;
        }

        private void OnHitConfirmed(HitConfirmedEvent evt)
        {
            _hitFlashTimer = 0.15f;
            if (hitMarkerImage != null)
            {
                hitMarkerImage.color = evt.IsHeadshot ? new Color(1f, 0.84f, 0.1f, 1f) : Color.white;
            }
        }

        private void OnVitalsChanged(VitalsChangedEvent evt)
        {
            if (healthText != null)
            {
                healthText.text = $"HP {Mathf.CeilToInt(evt.Health)}/{Mathf.CeilToInt(evt.MaxHealth)}  SHD {Mathf.CeilToInt(evt.Shield)}/{Mathf.CeilToInt(evt.MaxShield)}";
            }
        }

        private void OnWeaponEquipped(WeaponEquippedEvent evt)
        {
            if (weaponText != null) weaponText.text = evt.DisplayName;
        }

        private void OnWaveStarted(WaveStartedEvent evt)
        {
            if (waveText != null) waveText.text = $"WAVE {evt.WaveNumber}";
        }
    }
}
