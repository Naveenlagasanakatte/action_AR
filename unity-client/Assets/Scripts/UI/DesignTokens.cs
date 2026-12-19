using LightWars.Core;
using UnityEngine;

namespace LightWars.UI
{
    /// <summary>
    /// Original Light Wars AR visual design tokens, including high-contrast
    /// and colour-blind-safe icon/shape pairings.
    /// </summary>
    public static class DesignTokens
    {
        public static readonly Color PrimaryCyan = new Color(0.00f, 0.90f, 1.00f, 1f);     // #00E5FF
        public static readonly Color SecondaryAmber = new Color(1.00f, 0.70f, 0.00f, 1f);  // #FFB300
        public static readonly Color SurfaceDark = new Color(0.043f, 0.063f, 0.106f, 0.92f); // #0B101B
        public static readonly Color CardSurface = new Color(0.082f, 0.118f, 0.192f, 0.95f);
        public static readonly Color TextPrimary = new Color(0.95f, 0.97f, 1.00f, 1f);
        public static readonly Color TextMuted = new Color(0.65f, 0.73f, 0.84f, 1f);
        public static readonly Color StatusSafe = new Color(0.00f, 0.90f, 0.46f, 1f);
        public static readonly Color StatusDanger = new Color(1.00f, 0.24f, 0.35f, 1f);

        public const float MinTouchTargetDp = 48f;
        public const float SpaceXs = 4f;
        public const float SpaceSm = 8f;
        public const float SpaceMd = 16f;
        public const float SpaceLg = 24f;
        public const int BaseFontSize = 18;

        public static int ScaledFontSize(float textScale, int baseSize = BaseFontSize)
        {
            return Mathf.RoundToInt(baseSize * Mathf.Clamp(textScale, 0.85f, 1.40f));
        }

        public static Color GetTeamColor(byte teamIndex, ColourAssistMode mode)
        {
            if (mode == ColourAssistMode.HighContrast)
            {
                return teamIndex == 0 ? Color.cyan : Color.yellow;
            }
            if (mode == ColourAssistMode.Deuteranopia || mode == ColourAssistMode.Protanopia)
            {
                // Blue vs Orange (distinct under red-green deficiency)
                return teamIndex == 0 ? new Color(0.15f, 0.60f, 1.00f, 1f) : new Color(1.00f, 0.55f, 0.00f, 1f);
            }
            return teamIndex == 0 ? PrimaryCyan : StatusDanger;
        }

        /// <summary>
        /// Non-colour shape/text badge so team identity never relies on colour alone.
        /// </summary>
        public static string GetTeamBadge(byte teamIndex) => teamIndex == 0 ? "[▲ ALPHA]" : "[◆ OMEGA]";
    }
}
