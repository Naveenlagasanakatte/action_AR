using System;
using System.Collections.Generic;
using UnityEngine;

namespace LightWars.Core
{
    /// <summary>
    /// Data-driven ordered ladder of quality levels (Solo vs PvP) and refresh-rate-aware FPS divisor builder.
    /// </summary>
    [CreateAssetMenu(fileName = "QualityLadder", menuName = "LightWars/Perf/Quality Ladder")]
    public sealed class QualityLadder : ScriptableObject
    {
        [SerializeField] private QualitySettingsSnapshot[] soloLevels = BuildDefaultSoloLadder(60);
        [SerializeField] private QualitySettingsSnapshot[] pvpLevels = BuildDefaultPvpLadder(60);

        public QualitySettingsSnapshot[] GetLevels(GameModeKind mode) =>
            mode == GameModeKind.PvP ? pvpLevels : soloLevels;

        public static int[] BuildRefreshRateSteps(int displayRefreshHz)
        {
            // Cap at 60 fps even on 90/120 Hz displays; avoid 45 fps on 60 Hz panels (judder)
            if (displayRefreshHz >= 115) return new[] { 60, 40, 30 };
            if (displayRefreshHz >= 85) return new[] { 60, 45, 30 };
            return new[] { 60, 30 };
        }

        public static QualitySettingsSnapshot[] BuildDefaultSoloLadder(int displayRefreshHz)
        {
            int[] fps = BuildRefreshRateSteps(displayRefreshHz);
            int midFps = fps.Length > 2 ? fps[1] : fps[fps.Length - 1];
            int lowFps = fps[fps.Length - 1];

            return new[]
            {
                new QualitySettingsSnapshot { LevelIndex = 0, MlRateHz = 15f, MlBudgetMs = 3f, TargetFps = 60, VfxTier = QualityTier.High, RenderScale = 1.00f },
                new QualitySettingsSnapshot { LevelIndex = 1, MlRateHz = 10f, MlBudgetMs = 3f, TargetFps = 60, VfxTier = QualityTier.High, RenderScale = 1.00f },
                new QualitySettingsSnapshot { LevelIndex = 2, MlRateHz =  6f, MlBudgetMs = 3f, TargetFps = 60, VfxTier = QualityTier.High, RenderScale = 1.00f },
                new QualitySettingsSnapshot { LevelIndex = 3, MlRateHz =  6f, MlBudgetMs = 3f, TargetFps = midFps, VfxTier = QualityTier.High, RenderScale = 1.00f },
                new QualitySettingsSnapshot { LevelIndex = 4, MlRateHz =  6f, MlBudgetMs = 3f, TargetFps = lowFps, VfxTier = QualityTier.High, RenderScale = 1.00f },
                new QualitySettingsSnapshot { LevelIndex = 5, MlRateHz =  6f, MlBudgetMs = 2.5f, TargetFps = lowFps, VfxTier = QualityTier.Med, RenderScale = 1.00f },
                new QualitySettingsSnapshot { LevelIndex = 6, MlRateHz =  6f, MlBudgetMs = 2.0f, TargetFps = lowFps, VfxTier = QualityTier.Low, RenderScale = 1.00f },
                new QualitySettingsSnapshot { LevelIndex = 7, MlRateHz =  6f, MlBudgetMs = 2.0f, TargetFps = lowFps, VfxTier = QualityTier.Low, RenderScale = 0.85f },
                new QualitySettingsSnapshot { LevelIndex = 8, MlRateHz =  6f, MlBudgetMs = 2.0f, TargetFps = lowFps, VfxTier = QualityTier.Low, RenderScale = 0.70f },
                new QualitySettingsSnapshot { LevelIndex = 9, MlRateHz =  6f, MlBudgetMs = 1.5f, TargetFps = lowFps, VfxTier = QualityTier.Low, RenderScale = 0.70f, ReducedDepthUpdate = true, DisablePlaneDetectionAfterSetup = true, IsEmergency = true }
            };
        }

        public static QualitySettingsSnapshot[] BuildDefaultPvpLadder(int displayRefreshHz)
        {
            int[] fps = BuildRefreshRateSteps(displayRefreshHz);
            int midFps = fps.Length > 2 ? fps[1] : fps[fps.Length - 1];
            int lowFps = fps[fps.Length - 1];

            // PvP steps VFX & render rate BEFORE ML, and floors ML at 10 Hz until emergency
            return new[]
            {
                new QualitySettingsSnapshot { LevelIndex = 0, MlRateHz = 15f, MlBudgetMs = 3f, TargetFps = 60, VfxTier = QualityTier.High, RenderScale = 1.00f },
                new QualitySettingsSnapshot { LevelIndex = 1, MlRateHz = 15f, MlBudgetMs = 3f, TargetFps = 60, VfxTier = QualityTier.Med,  RenderScale = 1.00f },
                new QualitySettingsSnapshot { LevelIndex = 2, MlRateHz = 15f, MlBudgetMs = 3f, TargetFps = midFps, VfxTier = QualityTier.Med, RenderScale = 1.00f },
                new QualitySettingsSnapshot { LevelIndex = 3, MlRateHz = 15f, MlBudgetMs = 3f, TargetFps = lowFps, VfxTier = QualityTier.Low, RenderScale = 1.00f },
                new QualitySettingsSnapshot { LevelIndex = 4, MlRateHz = 10f, MlBudgetMs = 3f, TargetFps = lowFps, VfxTier = QualityTier.Low, RenderScale = 1.00f },
                new QualitySettingsSnapshot { LevelIndex = 5, MlRateHz = 10f, MlBudgetMs = 2.5f, TargetFps = lowFps, VfxTier = QualityTier.Low, RenderScale = 0.85f },
                new QualitySettingsSnapshot { LevelIndex = 6, MlRateHz = 10f, MlBudgetMs = 2.0f, TargetFps = lowFps, VfxTier = QualityTier.Low, RenderScale = 0.70f },
                new QualitySettingsSnapshot { LevelIndex = 7, MlRateHz =  6f, MlBudgetMs = 1.5f, TargetFps = lowFps, VfxTier = QualityTier.Low, RenderScale = 0.70f, ReducedDepthUpdate = true, DisablePlaneDetectionAfterSetup = true, IsEmergency = true }
            };
        }
    }
}
