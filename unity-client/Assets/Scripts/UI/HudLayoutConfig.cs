using System.Collections.Generic;
using LightWars.Core;
using UnityEngine;

namespace LightWars.UI
{
    /// <summary>
    /// Normalized [0..1] HUD chrome layout rects (excluding reticle & world-space diegetic items).
    /// Designed to stay <= 20% screen coverage at both 1080x2400 (20:9) and 720x1280 (16:9),
    /// with primary buttons in the lower 40% thumb-reach zone.
    /// </summary>
    [CreateAssetMenu(fileName = "HudLayoutConfig", menuName = "LightWars/UI/HUD Layout Config")]
    public sealed class HudLayoutConfig : ScriptableObject
    {
        [SerializeField] private bool leftHandedMirror;

        [Header("Chrome Normalized Rects (x, y, width, height)")]
        [SerializeField] private Rect topStripRect = new Rect(0.20f, 0.90f, 0.60f, 0.06f);      // 0.036
        [SerializeField] private Rect healthShieldRect = new Rect(0.03f, 0.04f, 0.28f, 0.09f);  // 0.0252
        [SerializeField] private Rect ammoReadoutRect = new Rect(0.03f, 0.14f, 0.18f, 0.06f);   // 0.0108
        [SerializeField] private Rect fireButtonRect = new Rect(0.76f, 0.05f, 0.20f, 0.16f);    // 0.0320
        [SerializeField] private Rect reloadButtonRect = new Rect(0.62f, 0.05f, 0.12f, 0.10f);  // 0.0120
        [SerializeField] private Rect grenadeButtonRect = new Rect(0.78f, 0.23f, 0.12f, 0.09f); // 0.0108
        [SerializeField] private Rect powerUpButtonRect = new Rect(0.64f, 0.23f, 0.12f, 0.09f); // 0.0108

        public bool LeftHandedMirror { get => leftHandedMirror; set => leftHandedMirror = value; }

        public List<Rect> GetChromeRects(bool? mirrorOverride = null)
        {
            bool mirror = mirrorOverride ?? leftHandedMirror;
            var list = new List<Rect>(7)
            {
                topStripRect,
                MirrorIf(healthShieldRect, mirror),
                MirrorIf(ammoReadoutRect, mirror),
                MirrorIf(fireButtonRect, mirror),
                MirrorIf(reloadButtonRect, mirror),
                MirrorIf(grenadeButtonRect, mirror),
                MirrorIf(powerUpButtonRect, mirror)
            };
            return list;
        }

        public static Rect MirrorIf(Rect r, bool mirror)
        {
            if (!mirror) return r;
            return new Rect(1f - r.xMax, r.y, r.width, r.height);
        }
    }
}
