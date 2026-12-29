using System.Collections.Generic;
using LightWars.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LightWars.Combat.Solo
{
    /// <summary>
    /// Minimal SoloArena scene coordinator wiring existing RunController, WaveDirector,
    /// PlayerVitals, and ScoringSystem with clearly labelled placeholder primitives.
    /// AR tracking is never fabricated in Editor or without an active AR device.
    /// </summary>
    public sealed class SoloArenaController : MonoBehaviour
    {
        private const int MagSize = 12;
        private const float ReloadDurationSec = 1.0f;

        [SerializeField] private Transform arenaRoot;
        [SerializeField] private Text statusText;
        [SerializeField] private int randomSeed = 2026;
        [SerializeField] private bool startRunAutomatically = true;

        private readonly List<GameObject> _activeDrones = new List<GameObject>(16);

        private EventBus _bus;
        private RunController _run;
        private WaveDirector _waves;
        private PlayerVitals _vitals;
        private ScoringSystem _scoring;

        private int _ammo = MagSize;
        private int _shotsFired;
        private int _shotsHit;
        private bool _reloading;
        private float _reloadTimer;
        private float _elapsedSec;
        private bool _transitioning;
        private bool _initialized;

        public bool IsArTrackingActive { get; private set; }
        public RunController Run => _run;
        public WaveDirector Waves => _waves;
        public int ActiveDroneCount => _activeDrones.Count;
        public int CurrentScore => _scoring != null ? _scoring.Score : 0;
        public int CurrentAmmo => _ammo;

        private void Awake()
        {
            InitializeSystems();
        }

        private void Start()
        {
            if (startRunAutomatically && _run != null && _run.State == RunState.Ready)
            {
                _run.StartRun();
                _waves.StartNextWave();
                PublishAmmo();
                RefreshStatus();
            }
        }

        private void OnEnable()
        {
            if (_waves != null) _waves.OnSpawnRequested += HandleSpawnRequested;
            if (_bus != null) _bus.Subscribe<PlayerDiedEvent>(HandlePlayerDied);
        }

        private void OnDisable()
        {
            if (_waves != null) _waves.OnSpawnRequested -= HandleSpawnRequested;
            if (_bus != null) _bus.Unsubscribe<PlayerDiedEvent>(HandlePlayerDied);
        }

        private void OnDestroy()
        {
            _waves?.StopRun();
            ClearSpawnedDrones();
            _initialized = false;
        }

        public void InitializeSystems()
        {
            if (_initialized) return;
            _initialized = true;

            if (Bootstrap.Services == null || !Bootstrap.Services.TryGet(out _bus))
            {
                // Standalone Editor fallback when SoloArena is opened directly without Bootstrap.
                _bus = new EventBus();
                Log.Warning("SoloArena", "Bootstrap.Services unavailable; using scene-local EventBus.");
            }

            // Never fabricate AR tracking success without a physical AR device/session.
            IsArTrackingActive = false;

            _run = new RunController(_bus);
            _waves = new WaveDirector(new SeededRandom(randomSeed), _bus);
            _vitals = new PlayerVitals(_bus);
            _scoring = new ScoringSystem();
        }

        private void Update()
        {
            if (!_initialized || _transitioning) return;

            float dt = Time.deltaTime;
            _elapsedSec += dt;

            if (_reloading)
            {
                _reloadTimer -= dt;
                if (_reloadTimer <= 0f)
                {
                    _reloading = false;
                    _ammo = MagSize;
                    _bus.Publish(new ReloadFinishedEvent("pistol", _ammo));
                    PublishAmmo();
                }
            }

            // Pass true in non-AR placeholder mode so Countdown advances without faking IsArTrackingActive.
            _run.Tick(dt, arIsTracking: true);

            if (_run.State == RunState.Playing)
            {
                _vitals.Tick(dt);
                _waves.Tick(dt, _activeDrones.Count, QualityTier.Med);
            }

            RefreshStatus();
        }

        public void OnClickFire()
        {
            if (!_initialized || _transitioning || _reloading) return;
            if (_ammo <= 0)
            {
                _bus.Publish(new DryFireEvent("pistol"));
                OnClickReload();
                return;
            }

            _ammo--;
            _shotsFired++;
            PublishAmmo();

            if (_activeDrones.Count > 0)
            {
                int idx = _activeDrones.Count - 1;
                GameObject drone = _activeDrones[idx];
                _activeDrones.RemoveAt(idx);
                if (drone != null) Destroy(drone);

                _shotsHit++;
                _scoring.RecordKill(DroneKind.Scout, HitZone.Body, _elapsedSec);
                _bus.Publish(new HitConfirmedEvent(false));
            }

            RefreshStatus();
        }

        public void OnClickReload()
        {
            if (!_initialized || _transitioning || _reloading || _ammo >= MagSize) return;
            _reloading = true;
            _reloadTimer = ReloadDurationSec;
            _bus.Publish(new ReloadStartedEvent("pistol", ReloadDurationSec));
        }

        public void OnClickEndRun()
        {
            FinishRun("COMPLETED");
        }

        private void HandleSpawnRequested(DroneKind kind)
        {
            float scale = kind switch
            {
                DroneKind.WardenBoss => 0.70f,
                DroneKind.Heavy => 0.45f,
                DroneKind.Gunner => 0.35f,
                _ => 0.30f
            };

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = $"Drone_{kind}_Placeholder_TODO";
            if (arenaRoot != null) go.transform.SetParent(arenaRoot, false);

            int idx = _activeDrones.Count;
            float x = ((idx % 5) - 2) * 0.9f;
            float z = 3.5f + (idx / 5) * 1.1f;
            go.transform.position = new Vector3(x, 1.4f, z);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<DroneVisualRig>();
            _activeDrones.Add(go);
        }

        private void HandlePlayerDied(PlayerDiedEvent _)
        {
            FinishRun("DEFEATED");
        }

        private void FinishRun(string outcomeLabel)
        {
            if (_transitioning) return;
            _transitioning = true;

            _waves?.StopRun();
            float accuracy = _shotsFired > 0 ? (float)_shotsHit / _shotsFired : 0f;
            int wave = _waves != null ? _waves.CurrentWave : 0;
            int score = _scoring != null ? _scoring.Score : 0;

            _run?.OnPlayerDied(score, wave, accuracy);
            if (Bootstrap.Services != null &&
                Bootstrap.Services.TryGet<ISoloRunResultStore>(out var store))
            {
                store.SetResult(new SoloRunResult(score, wave, accuracy, outcomeLabel));
            }

            ClearSpawnedDrones();
            SceneManager.LoadScene(SceneNames.Results, LoadSceneMode.Single);
        }

        private void PublishAmmo()
        {
            _bus?.Publish(new AmmoChangedEvent("pistol", _ammo, MagSize));
        }

        private void RefreshStatus()
        {
            if (statusText == null) return;
            string arLabel = IsArTrackingActive ? "AR: Tracking" : "AR: Placeholder (No Device)";
            int wave = _waves != null ? _waves.CurrentWave : 0;
            statusText.text =
                $"{arLabel}\n" +
                $"State: {_run.State} | Wave: {wave} | Targets: {_activeDrones.Count}\n" +
                $"Score: {CurrentScore} | Ammo: {_ammo}/{MagSize}";
        }

        private void ClearSpawnedDrones()
        {
            for (int i = 0; i < _activeDrones.Count; i++)
            {
                if (_activeDrones[i] != null) Destroy(_activeDrones[i]);
            }
            _activeDrones.Clear();
        }
    }
}
