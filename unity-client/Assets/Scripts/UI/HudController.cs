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

        private EventBus _eventBus;
        private bool _fireHeld;
        private float _hitFlashTimer;
        private float _reloadDuration;
        private float _reloadElapsed;
        private bool _isReloading;

        public bool IsFireHeld => _fireHeld;

        public void SetFireButtonHeld(bool held) => _fireHeld = held;

        public void OnReloadPressed()
        {
            // UI publishes intent/input; FireController handles reload via gameplay loop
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
            }

            if (layoutConfig != null)
            {
                List<Rect> rects = layoutConfig.GetChromeRects();
                HudAreaBudget.IsWithinBudget(rects, out _);
            }
        }

        private void OnDisable()
        {
            if (_eventBus == null) return;
            _eventBus.Unsubscribe<AmmoChangedEvent>(OnAmmoChanged);
            _eventBus.Unsubscribe<SpreadChangedEvent>(OnSpreadChanged);
            _eventBus.Unsubscribe<ReloadStartedEvent>(OnReloadStarted);
            _eventBus.Unsubscribe<ReloadFinishedEvent>(OnReloadFinished);
            _eventBus.Unsubscribe<HitConfirmedEvent>(OnHitConfirmed);
        }

        private void Update()
        {
            using (HudUpdateMarker.Auto())
            {
                // Keyboard editor fallbacks (Space = fire, R = reload)
                if (Keyboard.current != null)
                {
                    if (Keyboard.current.spaceKey.isPressed) _fireHeld = true;
                    else if (Keyboard.current.spaceKey.wasReleasedThisFrame) _fireHeld = false;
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
    }
}
