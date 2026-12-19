using System.Collections.Generic;
using LightWars.Core;
using UnityEngine;

namespace LightWars.UI
{
    public readonly struct CompassBlip
    {
        /// <summary>Normalized [-1..+1] strip position where 0 is dead-ahead, -1 is left edge, +1 is right edge.</summary>
        public readonly float NormalizedX;
        public readonly bool IsBehind;
        public readonly float RelativeAngleDeg;

        public CompassBlip(float normalizedX, bool isBehind, float relativeAngleDeg)
        {
            NormalizedX = normalizedX;
            IsBehind = isBehind;
            RelativeAngleDeg = relativeAngleDeg;
        }
    }

    /// <summary>
    /// Converts world target positions into compass strip bearings with clean 0/360 wrap-around
    /// and behind-player clamping.
    /// </summary>
    public static class CompassModel
    {
        public static float ComputeHeadingDegrees(Vector3 forwardXZ)
        {
            Vector2 f = new Vector2(forwardXZ.x, forwardXZ.z);
            if (f.sqrMagnitude < 1e-6f) return 0f;
            float deg = Mathf.Atan2(f.x, f.y) * Mathf.Rad2Deg;
            return (deg + 360f) % 360f;
        }

        public static float ComputeSignedDeltaDegrees(float fromHeadingDeg, float toBearingDeg)
        {
            float delta = (toBearingDeg - fromHeadingDeg + 540f) % 360f - 180f;
            return delta;
        }

        public static void EvaluateTargets(
            Vector3 viewerPos,
            Vector3 viewerForward,
            IReadOnlyList<ICompassTarget> targets,
            List<CompassBlip> results,
            float halfFovDeg = 90f)
        {
            results.Clear();
            if (targets == null || halfFovDeg <= 1f) return;

            float heading = ComputeHeadingDegrees(viewerForward);
            for (int i = 0; i < targets.Count; i++)
            {
                ICompassTarget t = targets[i];
                if (t == null || !t.IsActive) continue;

                Vector3 delta = t.WorldPosition - viewerPos;
                float bearing = ComputeHeadingDegrees(delta);
                float signed = ComputeSignedDeltaDegrees(heading, bearing);
                bool isBehind = Mathf.Abs(signed) > 90f;
                float normX = Mathf.Clamp(signed / halfFovDeg, -1f, 1f);
                results.Add(new CompassBlip(normX, isBehind, signed));
            }
        }
    }
}
