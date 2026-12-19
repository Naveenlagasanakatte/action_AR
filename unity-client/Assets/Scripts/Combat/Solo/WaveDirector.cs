using System;
using LightWars.Core;
using Unity.Profiling;

namespace LightWars.Combat.Solo
{
    public enum WaveState
    {
        Intermission = 0,
        Spawning = 1,
        Clearing = 2,
        Complete = 3,
        Boss = 4
    }

    /// <summary>
    /// Deterministic budget-based wave director: budget(w) = 8 + 5*w,
    /// costs Scout=1 / Gunner=2 / Heavy=4, Gunner from wave 2, Heavy from wave 4, Boss every 5th wave.
    /// </summary>
    public sealed class WaveDirector
    {
        public static readonly ProfilerMarker UpdateMarker = new ProfilerMarker("LightWars.WaveDirector.Update");

        public const float IntermissionSeconds = 5.0f;
        public const float BaseSpawnIntervalSec = 1.5f;

        private readonly IRandom _rng;
        private readonly EventBus _bus;
        private float _timer;
        private bool _runEnded;

        public int CurrentWave { get; private set; }
        public int RemainingBudget { get; private set; }
        public WaveState State { get; private set; } = WaveState.Intermission;

        public event Action<DroneKind> OnSpawnRequested;

        public WaveDirector(IRandom rng, EventBus bus)
        {
            _rng = rng ?? throw new ArgumentNullException(nameof(rng));
            _bus = bus;
            _timer = 0f;
        }

        public static int ComputeWaveBudget(int wave) => 8 + 5 * Math.Max(1, wave);

        public static int GetCost(DroneKind kind) => kind switch
        {
            DroneKind.Scout => 1,
            DroneKind.Gunner => 2,
            DroneKind.Heavy => 4,
            _ => 0
        };

        public static int GetMaxAlive(int wave, QualityTier tier)
        {
            int tierCap = SpawnPlanner.GetMaxAliveForTier(tier);
            return Math.Min(tierCap, 3 + wave / 2);
        }

        public void StopRun() => _runEnded = true;

        public void StartNextWave()
        {
            if (_runEnded) return;
            CurrentWave++;
            RemainingBudget = ComputeWaveBudget(CurrentWave);
            State = (CurrentWave % 5 == 0) ? WaveState.Boss : WaveState.Spawning;
            _timer = 0f;
            _bus?.Publish(new WaveStartedEvent(CurrentWave));

            if (State == WaveState.Boss)
            {
                _bus?.Publish(new BossSpawnedEvent("warden", BossWardenController.TotalMaxHp));
                OnSpawnRequested?.Invoke(DroneKind.WardenBoss);
                RemainingBudget = 0;
            }
        }

        public void Tick(float dt, int currentlyAliveCount, QualityTier tier, bool noDamageThisWave = false)
        {
            using (UpdateMarker.Auto())
            {
                if (_runEnded || dt <= 0f) return;

                if (State == WaveState.Intermission)
                {
                    _timer -= dt;
                    if (_timer <= 0f) StartNextWave();
                    return;
                }

                if (State == WaveState.Spawning)
                {
                    int maxAlive = GetMaxAlive(CurrentWave, tier);
                    _timer -= dt;
                    if (_timer <= 0f && RemainingBudget > 0 && currentlyAliveCount < maxAlive)
                    {
                        DroneKind pick = PickAffordableKind();
                        int cost = GetCost(pick);
                        if (cost <= RemainingBudget)
                        {
                            RemainingBudget -= cost;
                            OnSpawnRequested?.Invoke(pick);
                            _timer = BaseSpawnIntervalSec * _rng.Range(0.7f, 1.3f);
                        }
                    }

                    if (RemainingBudget <= 0) State = WaveState.Clearing;
                    return;
                }

                if ((State == WaveState.Clearing || State == WaveState.Boss) && currentlyAliveCount == 0)
                {
                    State = WaveState.Intermission;
                    _timer = IntermissionSeconds;
                    _bus?.Publish(new WaveClearedEvent(CurrentWave, noDamageThisWave));
                }
            }
        }

        private DroneKind PickAffordableKind()
        {
            if (CurrentWave >= 4 && RemainingBudget >= 4 && _rng.Range(0f, 1f) < 0.25f) return DroneKind.Heavy;
            if (CurrentWave >= 2 && RemainingBudget >= 2 && _rng.Range(0f, 1f) < 0.45f) return DroneKind.Gunner;
            return DroneKind.Scout;
        }
    }
}
