using System.Runtime.InteropServices;
using LightWars.Core;
using Unity.Profiling;
using UnityEngine;

namespace LightWars.Combat
{
    public static class HapticsSettings
    {
        private const string EnabledKey = "lw_haptics_enabled";
        private const string ScaleKey = "lw_haptics_scale";

        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(EnabledKey, 1) == 1;
            set => PlayerPrefs.SetInt(EnabledKey, value ? 1 : 0);
        }

        public static float IntensityScale
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(ScaleKey, 1.0f));
            set => PlayerPrefs.SetFloat(ScaleKey, Mathf.Clamp01(value));
        }
    }

    public sealed class EditorHapticsBackend : IHapticsService
    {
        public static readonly ProfilerMarker PlayMarker = new ProfilerMarker("LightWars.Haptics.Play");

        public bool IsSupported => true;
        public bool Enabled { get; set; } = true;
        public float IntensityScale { get; set; } = 1.0f;

        public void Play(HapticProfile profile)
        {
            using (PlayMarker.Auto())
            {
                if (!Enabled || IntensityScale <= 0f || profile == null || !profile.IsValid(out _)) return;
                Log.Debug("Haptics", $"Play profile={profile.name} scale={IntensityScale:F2}");
            }
        }

        public void Stop() { }
    }

    public sealed class IosHapticsBackend : IHapticsService
    {
        public static readonly ProfilerMarker PlayMarker = new ProfilerMarker("LightWars.Haptics.Play");

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern bool lw_haptics_is_supported();
        [DllImport("__Internal")] private static extern void lw_haptics_play_waveform(long[] timingsMs, int[] amplitudes, int count, float scale);
        [DllImport("__Internal")] private static extern void lw_haptics_stop();
#endif

        public bool IsSupported
        {
            get
            {
#if UNITY_IOS && !UNITY_EDITOR
                return lw_haptics_is_supported();
#else
                return false;
#endif
            }
        }

        public bool Enabled { get; set; } = true;
        public float IntensityScale { get; set; } = 1.0f;

        public void Play(HapticProfile profile)
        {
            using (PlayMarker.Auto())
            {
                if (!Enabled || IntensityScale <= 0f || profile == null || !profile.IsValid(out _)) return;
#if UNITY_IOS && !UNITY_EDITOR
                lw_haptics_play_waveform(profile.TimingsMs, profile.Amplitudes, profile.TimingsMs.Length, IntensityScale);
#endif
            }
        }

        public void Stop()
        {
#if UNITY_IOS && !UNITY_EDITOR
            lw_haptics_stop();
#endif
        }
    }

    public sealed class AndroidHapticsBackend : IHapticsService
    {
        public static readonly ProfilerMarker PlayMarker = new ProfilerMarker("LightWars.Haptics.Play");

#if UNITY_ANDROID && !UNITY_EDITOR
        private readonly AndroidJavaObject _vibrator;
        private readonly AndroidJavaClass _vibrationEffectClass;
        private readonly int _sdkInt;
        private readonly bool _hasAmplitudeControl;
#endif

        public bool IsSupported { get; }
        public bool Enabled { get; set; } = true;
        public float IntensityScale { get; set; } = 1.0f;

        public AndroidHapticsBackend()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var version = new AndroidJavaClass("android.os.Build$VERSION");
            _sdkInt = version.GetStatic<int>("SDK_INT");

            using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");

            if (_sdkInt >= 31)
            {
                using var vm = activity.Call<AndroidJavaObject>("getSystemService", "vibrator_manager");
                _vibrator = vm?.Call<AndroidJavaObject>("getDefaultVibrator");
            }
            else
            {
                _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
            }

            if (_vibrator != null)
            {
                IsSupported = _vibrator.Call<bool>("hasVibrator");
                if (_sdkInt >= 26)
                {
                    _hasAmplitudeControl = _vibrator.Call<bool>("hasAmplitudeControl");
                    _vibrationEffectClass = new AndroidJavaClass("android.os.VibrationEffect");
                }
            }
#endif
        }

        public void Play(HapticProfile profile)
        {
            using (PlayMarker.Auto())
            {
                if (!IsSupported || !Enabled || IntensityScale <= 0f || profile == null || !profile.IsValid(out _)) return;

#if UNITY_ANDROID && !UNITY_EDITOR
                if (_sdkInt >= 26 && _hasAmplitudeControl)
                {
                    int[] scaled = new int[profile.Amplitudes.Length];
                    for (int i = 0; i < scaled.Length; i++)
                    {
                        scaled[i] = Mathf.Clamp(Mathf.RoundToInt(profile.Amplitudes[i] * IntensityScale), 0, 255);
                    }
                    using var effect = _vibrationEffectClass.CallStatic<AndroidJavaObject>("createWaveform", profile.TimingsMs, scaled, -1);
                    _vibrator.Call("vibrate", effect);
                }
                else
                {
                    // API 24-25 or no amplitude control: legacy on/off waveform (0ms initial delay + timings)
                    long[] legacy = new long[profile.TimingsMs.Length + 1];
                    legacy[0] = 0;
                    for (int i = 0; i < profile.TimingsMs.Length; i++)
                    {
                        legacy[i + 1] = profile.TimingsMs[i];
                    }
                    _vibrator.Call("vibrate", legacy, -1);
                }
#endif
            }
        }

        public void Stop()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            _vibrator?.Call("cancel");
#endif
        }
    }
}
