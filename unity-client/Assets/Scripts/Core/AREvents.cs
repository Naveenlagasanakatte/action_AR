using System;
using UnityEngine;

namespace LightWars.Core
{
    public enum ARGateState
    {
        CheckingSupport = 0,
        Unsupported = 1,
        NeedsInstall = 2,
        Installing = 3,
        PermissionRequired = 4,
        PermissionDenied = 5,
        Ready = 6,
        Tracking = 7,
        Lost = 8
    }

    public enum PermissionState
    {
        Unknown = 0,
        Granted = 1,
        Denied = 2,
        DeniedPermanently = 3
    }

    public readonly struct ARSessionGateStateChangedEvent
    {
        public readonly ARGateState State;
        public readonly PermissionState Permission;
        public readonly string Reason;

        public ARSessionGateStateChangedEvent(ARGateState state, PermissionState permission, string reason = "")
        {
            State = state;
            Permission = permission;
            Reason = reason ?? string.Empty;
        }
    }

    public readonly struct LightEstimateEvent
    {
        public readonly float NormalizedBrightness;
        public readonly float? AverageBrightness;
        public readonly float? AverageIntensityLumens;
        public readonly float? ColorTemperatureKelvin;
        public readonly Color? ColorCorrection;
        public readonly Vector3? MainLightDirection;
        public readonly float? MainLightIntensityLumens;

        public LightEstimateEvent(
            float normalizedBrightness,
            float? averageBrightness,
            float? averageIntensityLumens,
            float? colorTemperatureKelvin,
            Color? colorCorrection,
            Vector3? mainLightDirection,
            float? mainLightIntensityLumens)
        {
            NormalizedBrightness = normalizedBrightness;
            AverageBrightness = averageBrightness;
            AverageIntensityLumens = averageIntensityLumens;
            ColorTemperatureKelvin = colorTemperatureKelvin;
            ColorCorrection = colorCorrection;
            MainLightDirection = mainLightDirection;
            MainLightIntensityLumens = mainLightIntensityLumens;
        }
    }

    public readonly struct LowLightEvent
    {
        public readonly float NormalizedBrightness;
        public LowLightEvent(float normalizedBrightness) { NormalizedBrightness = normalizedBrightness; }
    }

    public readonly struct LightRestoredEvent
    {
        public readonly float NormalizedBrightness;
        public LightRestoredEvent(float normalizedBrightness) { NormalizedBrightness = normalizedBrightness; }
    }
}
