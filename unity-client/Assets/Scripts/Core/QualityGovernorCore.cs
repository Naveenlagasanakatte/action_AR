using System;
using System.Collections.Generic;

namespace LightWars.Core
{
    /// <summary>
    /// Pure-C# thermal & performance governor with hysteresis, thermal floors, anti-flap backoff,
    /// warm-up/background/tracking-lost ignore windows, battery saver floor, and low-memory response.
    /// </summary>
    public sealed class QualityGovernorCore
    {
        public const float StepDownSustainSec = 3.0f;
        public const float MinStepDownIntervalSec = 5.0f;
        public const float StepUpP95SustainSec = 45.0f;
        public const float MinStepUpDwellSec = 60.0f;
        public const float AntiFlapWindowSec = 60.0f;
        public const float AntiFlapStableResetSec = 600.0f;
        public const float MaxRecoveryWaitSec = 600.0f;
        public const float SceneLoadIgnoreSec = 5.0f;

        private readonly IThermalSource _thermal;
        private readonly IFrameStatsSource _frames;
        private readonly IBatteryInfo _battery;
        private readonly IPowerModeSource _powerMode;
        private readonly IGameModeSource _gameMode;
        private readonly IMemoryPressureSource _memory;
        private readonly ITimeSource _time;
        private readonly EventBus _bus;
        private readonly List<IQualityApplier> _appliers = new List<IQualityApplier>(8);

        private QualitySettingsSnapshot[] _soloLadder;
        private QualitySettingsSnapshot[] _pvpLadder;

        private double _lastStepDownTime = -100.0;
        private double _lastStepUpTime = -100.0;
        private double _levelEnteredTime;
        private double _sceneStartTime;
        private double _overBudgetStart = -1.0;
        private double _underBudgetStart = -1.0;
        private float _currentRecoveryWaitSec = StepUpP95SustainSec;
        private ThermalLevel _lastThermal = ThermalLevel.None;
        private bool _batterySaver;
        private bool _suggestedBatterySaver;

        public int CurrentLevelIndex { get; private set; }
        public QualitySettingsSnapshot CurrentSnapshot { get; private set; }
        public int? ForcedLevelOverride { get; set; }

        public QualityGovernorCore(
            IThermalSource thermal,
            IFrameStatsSource frames,
            IBatteryInfo battery,
            IPowerModeSource powerMode,
            IGameModeSource gameMode,
            IMemoryPressureSource memory,
            ITimeSource time,
            EventBus bus,
            int displayRefreshHz = 60)
        {
            _thermal = thermal;
            _frames = frames;
            _battery = battery;
            _powerMode = powerMode;
            _gameMode = gameMode;
            _memory = memory;
            _time = time;
            _bus = bus;

            _soloLadder = QualityLadder.BuildDefaultSoloLadder(displayRefreshHz);
            _pvpLadder = QualityLadder.BuildDefaultPvpLadder(displayRefreshHz);
            _sceneStartTime = _time.NowSeconds;
            _levelEnteredTime = _sceneStartTime;
            ApplySnapshot(0, "Init");
        }

        public void SetLadders(QualitySettingsSnapshot[] solo, QualitySettingsSnapshot[] pvp)
        {
            if (solo != null && solo.Length > 0) _soloLadder = solo;
            if (pvp != null && pvp.Length > 0) _pvpLadder = pvp;
        }

        public void RegisterApplier(IQualityApplier applier)
        {
            if (applier != null && !_appliers.Contains(applier)) _appliers.Add(applier);
        }

        public void NotifySceneLoaded() => _sceneStartTime = _time.NowSeconds;

        public void SetBatterySaver(bool enabled)
        {
            if (_batterySaver == enabled) return;
            _batterySaver = enabled;
            _bus?.Publish(new BatterySaverChangedEvent(enabled, isAutoSuggestion: false));
            EvaluateBatterySaverFloor();
        }

        [HotPath]
        public void Tick()
        {
            using (PerfMarkers.GovernorUpdate.Auto())
            {
                double now = _time.NowSeconds;
                GameModeKind mode = _gameMode.CurrentMode;
                QualitySettingsSnapshot[] ladder = mode == GameModeKind.PvP ? _pvpLadder : _soloLadder;
                int maxIdx = ladder.Length - 1;

                if (ForcedLevelOverride.HasValue)
                {
                    int forced = Math.Clamp(ForcedLevelOverride.Value, 0, maxIdx);
                    if (forced != CurrentLevelIndex) ApplySnapshot(forced, "ForcedOverride");
                    return;
                }

                // Lobby/menus run at L4-equivalent (30 fps, ML off)
                if (mode == GameModeKind.Lobby)
                {
                    var lobbySnap = new QualitySettingsSnapshot
                    {
                        LevelIndex = 4,
                        MlRateHz = 0f,
                        MlBudgetMs = 0f,
                        TargetFps = 30,
                        VfxTier = QualityTier.Med,
                        RenderScale = 1.0f
                    };
                    if (CurrentSnapshot.MlRateHz != 0f || CurrentSnapshot.TargetFps != 30)
                    {
                        CurrentLevelIndex = 4;
                        CurrentSnapshot = lobbySnap;
                        DispatchAppliers(lobbySnap);
                    }
                    return;
                }

                // Low memory pressure
                if (_memory != null && _memory.ConsumeLowMemoryFlag() && CurrentLevelIndex < maxIdx)
                {
                    StepTo(Math.Min(maxIdx, CurrentLevelIndex + 1), "LowMemory", ladder, now, isDown: true);
                }

                // Battery saver auto-suggestion
                if (!_suggestedBatterySaver &&
                    ((_battery.BatteryLevel01 >= 0f && _battery.BatteryLevel01 <= 0.20f) ||
                     _powerMode.IsOsLowPowerMode ||
                     _thermal.CurrentThermal >= ThermalLevel.Moderate))
                {
                    _suggestedBatterySaver = true;
                    _bus?.Publish(new BatterySaverChangedEvent(_batterySaver, isAutoSuggestion: true));
                }

                ThermalLevel thermal = _thermal.CurrentThermal;
                if (thermal != _lastThermal)
                {
                    if (thermal > _lastThermal && thermal >= ThermalLevel.Moderate)
                    {
                        _bus?.Publish(new ThermalWarningEvent(thermal));
                    }
                    _lastThermal = thermal;
                }

                // Critical thermal -> jump straight to emergency level
                if (thermal == ThermalLevel.Critical)
                {
                    if (CurrentLevelIndex != maxIdx)
                    {
                        StepTo(maxIdx, "ThermalCritical", ladder, now, isDown: true);
                    }
                    _bus?.Publish(new HeatCriticalEvent(mode == GameModeKind.Solo));
                    return;
                }

                // Thermal floors
                int floorIdx = GetThermalFloorIndex(thermal, mode, maxIdx);
                if (CurrentLevelIndex < floorIdx)
                {
                    StepTo(floorIdx, GetThermalFloorReason(thermal), ladder, now, isDown: true);
                    return;
                }

                // Android headroom >= 0.85 triggers one pre-emptive step
                if (!float.IsNaN(_thermal.ThermalHeadroom) && _thermal.ThermalHeadroom >= 0.85f &&
                    CurrentLevelIndex < maxIdx && (now - _lastStepDownTime) >= MinStepDownIntervalSec)
                {
                    StepTo(CurrentLevelIndex + 1, "ThermalHeadroom", ladder, now, isDown: true);
                    return;
                }

                // Ignore frame-time triggers during load, background, or AR tracking loss
                if ((now - _sceneStartTime) < SceneLoadIgnoreSec ||
                    _gameMode.IsSceneLoadingOrBackground ||
                    !_gameMode.IsArTrackingReady)
                {
                    _overBudgetStart = -1.0;
                    _underBudgetStart = -1.0;
                    return;
                }

                float targetMs = 1000f / Math.Max(1, CurrentSnapshot.TargetFps);
                float p95 = _frames.P95FrameMs3s;

                if (p95 > targetMs * 1.2f)
                {
                    _underBudgetStart = -1.0;
                    if (_overBudgetStart < 0.0) _overBudgetStart = now;
                    if ((now - _overBudgetStart) >= StepDownSustainSec &&
                        (now - _lastStepDownTime) >= MinStepDownIntervalSec &&
                        CurrentLevelIndex < maxIdx)
                    {
                        StepTo(CurrentLevelIndex + 1, "FrameP95OverBudget", ladder, now, isDown: true);
                        _overBudgetStart = -1.0;
                    }
                }
                else if (p95 > 0f && p95 < targetMs * 0.8f &&
                         thermal <= ThermalLevel.Light &&
                         (_battery.BatteryLevel01 < 0f || _battery.BatteryLevel01 > 0.20f) &&
                         !_powerMode.IsOsLowPowerMode &&
                         !_batterySaver)
                {
                    _overBudgetStart = -1.0;
                    if (_underBudgetStart < 0.0) _underBudgetStart = now;

                    // Light thermal = no recovery above current level; reset anti-flap after 10 stable minutes
                    if ((now - _levelEnteredTime) >= AntiFlapStableResetSec)
                    {
                        _currentRecoveryWaitSec = StepUpP95SustainSec;
                    }

                    if (thermal < ThermalLevel.Light &&
                        (now - _underBudgetStart) >= _currentRecoveryWaitSec &&
                        (now - _levelEnteredTime) >= MinStepUpDwellSec &&
                        CurrentLevelIndex > 0)
                    {
                        StepTo(CurrentLevelIndex - 1, "HeadroomRecovery", ladder, now, isDown: false);
                        _underBudgetStart = -1.0;
                    }
                }
                else
                {
                    _overBudgetStart = -1.0;
                    _underBudgetStart = -1.0;
                }
            }
        }

        private void EvaluateBatterySaverFloor()
        {
            if (!_batterySaver) return;
            GameModeKind mode = _gameMode.CurrentMode;
            QualitySettingsSnapshot[] ladder = mode == GameModeKind.PvP ? _pvpLadder : _soloLadder;
            int minIdx = mode == GameModeKind.PvP ? 4 : 6;
            minIdx = Math.Min(minIdx, ladder.Length - 1);
            if (CurrentLevelIndex < minIdx)
            {
                StepTo(minIdx, "BatterySaver", ladder, _time.NowSeconds, isDown: true);
            }
        }

        private static string GetThermalFloorReason(ThermalLevel thermal) => thermal switch
        {
            ThermalLevel.Moderate => "ThermalFloor:Moderate",
            ThermalLevel.Severe => "ThermalFloor:Severe",
            ThermalLevel.Critical => "ThermalFloor:Critical",
            _ => "ThermalFloor"
        };

        private static int GetThermalFloorIndex(ThermalLevel thermal, GameModeKind mode, int maxIdx)
        {
            if (mode == GameModeKind.PvP)
            {
                return thermal switch
                {
                    ThermalLevel.Moderate => Math.Min(2, maxIdx),
                    ThermalLevel.Severe => Math.Min(4, maxIdx),
                    ThermalLevel.Critical => maxIdx,
                    _ => 0
                };
            }
            return thermal switch
            {
                ThermalLevel.Moderate => Math.Min(3, maxIdx),
                ThermalLevel.Severe => Math.Min(6, maxIdx),
                ThermalLevel.Critical => maxIdx,
                _ => 0
            };
        }

        private void StepTo(int nextIdx, string reason, QualitySettingsSnapshot[] ladder, double now, bool isDown)
        {
            int prev = CurrentLevelIndex;
            if (prev == nextIdx) return;

            if (isDown)
            {
                if ((now - _lastStepUpTime) <= AntiFlapWindowSec)
                {
                    _currentRecoveryWaitSec = Math.Min(MaxRecoveryWaitSec, _currentRecoveryWaitSec * 2f);
                }
                _lastStepDownTime = now;
            }
            else
            {
                _lastStepUpTime = now;
            }

            _levelEnteredTime = now;
            ApplySnapshot(nextIdx, reason, ladder);
        }

        private void ApplySnapshot(int idx, string reason, QualitySettingsSnapshot[] ladderOverride = null)
        {
            QualitySettingsSnapshot[] ladder = ladderOverride ??
                (_gameMode.CurrentMode == GameModeKind.PvP ? _pvpLadder : _soloLadder);
            idx = Math.Clamp(idx, 0, ladder.Length - 1);
            int prev = CurrentLevelIndex;
            CurrentLevelIndex = idx;
            CurrentSnapshot = ladder[idx];

            DispatchAppliers(CurrentSnapshot);
            _bus?.Publish(new QualityLevelChangedEvent(prev, idx, reason, _thermal.CurrentThermal, _frames.P95FrameMs3s));
        }

        private void DispatchAppliers(in QualitySettingsSnapshot snap)
        {
            for (int i = 0; i < _appliers.Count; i++)
            {
                _appliers[i].Apply(in snap);
            }
        }
    }
}
