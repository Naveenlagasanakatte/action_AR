using UnityEngine;

namespace LightWars.Core
{
    [CreateAssetMenu(fileName = "HapticProfile", menuName = "LightWars/Audio & Haptics/Haptic Profile")]
    public sealed class HapticProfile : ScriptableObject
    {
        public const int MaxDurationMs = 400;

        [SerializeField] private long[] timingsMs = { 15 };
        [SerializeField] private int[] amplitudes = { 200 };

        public long[] TimingsMs => timingsMs;
        public int[] Amplitudes => amplitudes;

        public void SetPatternForTesting(long[] newTimings, int[] newAmplitudes)
        {
            timingsMs = newTimings;
            amplitudes = newAmplitudes;
        }

        public bool IsValid(out string error)
        {
            if (timingsMs == null || amplitudes == null || timingsMs.Length == 0)
            {
                error = "Timings and amplitudes must be non-empty.";
                return false;
            }
            if (timingsMs.Length != amplitudes.Length)
            {
                error = $"Timings length ({timingsMs.Length}) must equal amplitudes length ({amplitudes.Length}).";
                return false;
            }

            long totalMs = 0;
            for (int i = 0; i < timingsMs.Length; i++)
            {
                if (timingsMs[i] <= 0)
                {
                    error = $"Timing at index {i} must be > 0 ms.";
                    return false;
                }
                if (amplitudes[i] < 0 || amplitudes[i] > 255)
                {
                    error = $"Amplitude at index {i} must be in [0..255].";
                    return false;
                }
                totalMs += timingsMs[i];
            }

            if (totalMs > MaxDurationMs)
            {
                error = $"Total haptic duration ({totalMs} ms) exceeds cap ({MaxDurationMs} ms).";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private void OnValidate()
        {
            if (timingsMs == null || timingsMs.Length == 0) timingsMs = new long[] { 15 };
            if (amplitudes == null || amplitudes.Length != timingsMs.Length)
            {
                int[] resized = new int[timingsMs.Length];
                if (amplitudes != null)
                {
                    for (int i = 0; i < Mathf.Min(amplitudes.Length, resized.Length); i++)
                    {
                        resized[i] = amplitudes[i];
                    }
                }
                amplitudes = resized;
            }

            for (int i = 0; i < timingsMs.Length; i++)
            {
                if (timingsMs[i] < 1) timingsMs[i] = 1;
                amplitudes[i] = Mathf.Clamp(amplitudes[i], 0, 255);
            }
        }
    }
}
