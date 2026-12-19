using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Platform
{
    public sealed class IosThermalAndPowerBridge : IThermalSource, IPowerModeSource
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void lw_thermal_init();
        [DllImport("__Internal")] private static extern int lw_thermal_get_state();
        [DllImport("__Internal")] private static extern bool lw_power_is_low_power_mode();
#endif
        private double _lastPollSec = -10.0;
        public ThermalLevel CurrentThermal { get; private set; } = ThermalLevel.None;
        public float ThermalHeadroom => float.NaN;
        public bool IsOsLowPowerMode { get; private set; }

        public IosThermalAndPowerBridge()
        {
#if UNITY_IOS && !UNITY_EDITOR
            lw_thermal_init();
#endif
        }

        public void PollAt1Hz(double nowSec)
        {
            if (nowSec - _lastPollSec < 1.0) return;
            _lastPollSec = nowSec;
#if UNITY_IOS && !UNITY_EDITOR
            CurrentThermal = ThermalNormalization.FromIosThermalState(lw_thermal_get_state());
            IsOsLowPowerMode = lw_power_is_low_power_mode();
#endif
        }
    }

    public sealed class AndroidThermalAndPowerBridge : IThermalSource, IPowerModeSource, IBatteryInfo
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        private readonly AndroidJavaClass _bridgeClass;
        private readonly int _sdkInt;
#endif
        private double _lastPollSec = -10.0;
        public ThermalLevel CurrentThermal { get; private set; } = ThermalLevel.None;
        public float ThermalHeadroom { get; private set; } = float.NaN;
        public bool IsOsLowPowerMode { get; private set; }
        public float BatteryLevel01 { get; private set; } = -1f;
        public float BatteryTempC { get; private set; } = float.NaN;

        public AndroidThermalAndPowerBridge()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var version = new AndroidJavaClass("android.os.Build$VERSION");
            _sdkInt = version.GetStatic<int>("SDK_INT");
            _bridgeClass = new AndroidJavaClass("com.lightwars.ar.LightWarsThermalBridge");
            using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
            _bridgeClass.CallStatic("init", activity);
#endif
        }

        public void PollAt1Hz(double nowSec)
        {
            if (nowSec - _lastPollSec < 1.0) return;
            _lastPollSec = nowSec;
#if UNITY_ANDROID && !UNITY_EDITOR
            BatteryTempC = _bridgeClass.CallStatic<float>("getBatteryTempC");
            BatteryLevel01 = _bridgeClass.CallStatic<float>("getBatteryLevel01");
            IsOsLowPowerMode = _bridgeClass.CallStatic<bool>("isPowerSaveMode");
            ThermalHeadroom = _bridgeClass.CallStatic<float>("pollThermalHeadroom");
            CurrentThermal = _sdkInt >= 29
                ? ThermalNormalization.FromAndroidThermalStatus(_bridgeClass.CallStatic<int>("getThermalStatus"))
                : ThermalNormalization.FromBatteryTempFallback(BatteryTempC);
#endif
        }
    }

    /// <summary>Editor & soak-test thermal simulator with scripted timeline support.</summary>
    public sealed class ThermalSimulator : IThermalSource
    {
        public readonly struct Keyframe
        {
            public readonly float TimeSec;
            public readonly ThermalLevel Level;
            public readonly float Headroom;
            public Keyframe(float timeSec, ThermalLevel level, float headroom = float.NaN)
            {
                TimeSec = timeSec; Level = level; Headroom = headroom;
            }
        }

        private readonly List<Keyframe> _timeline = new List<Keyframe>();
        public ThermalLevel CurrentThermal { get; set; } = ThermalLevel.None;
        public float ThermalHeadroom { get; set; } = float.NaN;

        public void AddKeyframe(float timeSec, ThermalLevel level, float headroom = float.NaN)
        {
            _timeline.Add(new Keyframe(timeSec, level, headroom));
        }

        public void EvaluateTimeline(float elapsedSec)
        {
            for (int i = _timeline.Count - 1; i >= 0; i--)
            {
                if (elapsedSec >= _timeline[i].TimeSec)
                {
                    CurrentThermal = _timeline[i].Level;
                    ThermalHeadroom = _timeline[i].Headroom;
                    return;
                }
            }
        }
    }

    public static class BatterySaverService
    {
        private const string Key = "lw_battery_saver";
        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(Key, 0) == 1;
            set => PlayerPrefs.SetInt(Key, value ? 1 : 0);
        }
    }
}
