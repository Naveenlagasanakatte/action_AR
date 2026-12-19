using System;

namespace LightWars.Core
{
    public enum ThermalLevel
    {
        None = 0,
        Light = 1,
        Moderate = 2,
        Severe = 3,
        Critical = 4
    }

    public enum GameModeKind
    {
        Lobby = 0,
        Solo = 1,
        PvP = 2
    }

    public enum BottleneckKind
    {
        Unknown = 0,
        CpuMain = 1,
        RenderThread = 2,
        Gpu = 3
    }

    [Serializable]
    public struct QualitySettingsSnapshot
    {
        public int LevelIndex;
        public float MlRateHz;
        public float MlBudgetMs;
        public int TargetFps;
        public QualityTier VfxTier;
        public float RenderScale;
        public bool ReducedDepthUpdate;
        public bool DisablePlaneDetectionAfterSetup;
        public bool IsEmergency;
    }

    public interface IThermalSource
    {
        ThermalLevel CurrentThermal { get; }
        /// <summary>0..1+ thermal headroom (Android API 30+), or float.NaN when unavailable.</summary>
        float ThermalHeadroom { get; }
    }

    public interface IFrameStatsSource
    {
        float P95FrameMs3s { get; }
        float P95FrameMs30s { get; }
        BottleneckKind LastBottleneck { get; }
    }

    public interface IBatteryInfo
    {
        float BatteryLevel01 { get; } // 0..1, or -1 if unknown
        float BatteryTempC { get; }   // Celsius, or NaN if unknown
    }

    public interface IPowerModeSource
    {
        bool IsOsLowPowerMode { get; }
    }

    public interface IGameModeSource
    {
        GameModeKind CurrentMode { get; }
        bool IsSceneLoadingOrBackground { get; }
        bool IsArTrackingReady { get; }
    }

    public interface IMemoryPressureSource
    {
        bool ConsumeLowMemoryFlag();
    }

    public interface IQualityApplier
    {
        void Apply(in QualitySettingsSnapshot settings);
    }
}
