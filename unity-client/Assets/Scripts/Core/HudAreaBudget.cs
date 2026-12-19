using System.Collections.Generic;
using UnityEngine;

namespace LightWars.Core
{
    /// <summary>
    /// Computes exact union-of-rects screen coverage for HUD chrome elements in [0,1]x[0,1]
    /// (excluding center reticle and world-space diegetic items) and enforces <= 20% screen area.
    /// </summary>
    public static class HudAreaBudget
    {
        public const float MaxChromeCoverage = 0.20f;

        public static float CalculateNormalizedCoverage(IReadOnlyList<Rect> normalizedRects)
        {
            if (normalizedRects == null || normalizedRects.Count == 0) return 0f;

            var xs = new List<float>(normalizedRects.Count * 2);
            var ys = new List<float>(normalizedRects.Count * 2);
            var clamped = new List<Rect>(normalizedRects.Count);

            for (int i = 0; i < normalizedRects.Count; i++)
            {
                Rect r = normalizedRects[i];
                float xMin = Mathf.Clamp01(r.xMin);
                float xMax = Mathf.Clamp01(r.xMax);
                float yMin = Mathf.Clamp01(r.yMin);
                float yMax = Mathf.Clamp01(r.yMax);
                if (xMax <= xMin || yMax <= yMin) continue;

                clamped.Add(Rect.MinMaxRect(xMin, yMin, xMax, yMax));
                xs.Add(xMin);
                xs.Add(xMax);
                ys.Add(yMin);
                ys.Add(yMax);
            }

            if (clamped.Count == 0) return 0f;

            xs.Sort();
            ys.Sort();

            float totalArea = 0f;
            for (int xi = 0; xi < xs.Count - 1; xi++)
            {
                float dx = xs[xi + 1] - xs[xi];
                if (dx <= 1e-6f) continue;

                float midX = 0.5f * (xs[xi] + xs[xi + 1]);
                for (int yi = 0; yi < ys.Count - 1; yi++)
                {
                    float dy = ys[yi + 1] - ys[yi];
                    if (dy <= 1e-6f) continue;

                    float midY = 0.5f * (ys[yi] + ys[yi + 1]);
                    if (ContainsPoint(clamped, midX, midY))
                    {
                        totalArea += dx * dy;
                    }
                }
            }

            return totalArea;
        }

        public static bool IsWithinBudget(IReadOnlyList<Rect> normalizedRects, out float coverage)
        {
            coverage = CalculateNormalizedCoverage(normalizedRects);
            if (coverage > MaxChromeCoverage)
            {
                Log.Warning("HudAreaBudget", $"HUD chrome coverage {coverage:P1} exceeds {MaxChromeCoverage:P0} cap.");
                return false;
            }
            return true;
        }

        public static Rect ClampToSafeArea(Rect normalizedRect, Rect safeAreaPx, float screenWidth, float screenHeight)
        {
            if (screenWidth <= 0f || screenHeight <= 0f) return normalizedRect;

            float safeXMin = safeAreaPx.xMin / screenWidth;
            float safeXMax = safeAreaPx.xMax / screenWidth;
            float safeYMin = safeAreaPx.yMin / screenHeight;
            float safeYMax = safeAreaPx.yMax / screenHeight;

            float xMin = Mathf.Max(normalizedRect.xMin, safeXMin);
            float xMax = Mathf.Min(normalizedRect.xMax, safeXMax);
            float yMin = Mathf.Max(normalizedRect.yMin, safeYMin);
            float yMax = Mathf.Min(normalizedRect.yMax, safeYMax);
            return xMax > xMin && yMax > yMin ? Rect.MinMaxRect(xMin, yMin, xMax, yMax) : Rect.zero;
        }

        private static bool ContainsPoint(List<Rect> rects, float x, float y)
        {
            for (int i = 0; i < rects.Count; i++)
            {
                Rect r = rects[i];
                if (x >= r.xMin && x <= r.xMax && y >= r.yMin && y <= r.yMax) return true;
            }
            return false;
        }
    }
}
