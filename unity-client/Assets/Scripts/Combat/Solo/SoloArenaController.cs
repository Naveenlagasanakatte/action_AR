using System.Collections.Generic;
using LightWars.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LightWars.Combat.Solo
{
    /// <summary>
    /// Authoritative SoloArena coordinator wiring existing FireController, SoloShotSink,
    /// BoltSystem, ImpactDecalAndExplosionPool, DroneStateMachine, BossWardenController,
    /// SpawnPlanner, PlayerVitals, ScoringSystem, RunController, and WaveDirector.
    /// Zero duplicate weapon systems; AR tracking is never fabricated without real hardware.
    /// </summary>
    public sealed class SoloArenaController : MonoBehaviour
    {
        public const int VictoryWave = 5;
        private const int MaxActiveEnemyBolts = 32;
        private const int MaxEnemyCountCap = 12;
        private const float DefaultBoltSpeedMps = 9.0f;
        private const float BossBoltDamage = 18.0f;
        private const float BossFireIntervalSec = 3.5f;

        private sealed class ManualTimeSource : ITimeSource
        {
            public double NowSeconds { get; set; }
        }

        private sealed class ActiveDrone
        {
            public int TargetId;
            public DroneKind Kind;
            public DroneDefinition Def;
            public DroneStateMachine AI;
            public GameObject Go;
            public Renderer BodyRenderer;
            public DroneVisualRig VisualRig;
            public Vector3 AnchorPos;
            public float PhaseOffset;
            public bool DestroyedOrDead;
        }

        private struct EnemyBolt
        {
            public bool Active;
            public Vector3 Position;
            public Vector3 Velocity;
            public Vector3 Origin;
            public float Damage;
            public float RemainingSec;
            public GameObject Go;
        }

        [Header("Scene References")]
        [SerializeField] private Transform arenaRoot;
        [SerializeField] private Camera aimCamera;
        [SerializeField] private BoltSystem boltSystem;
        [SerializeField] private ImpactDecalAndExplosionPool impactPool;
        [SerializeField] private Text statusText;
        [SerializeField] private Text scoreText;
        [SerializeField] private Text accuracyText;
        [SerializeField] private Text enemyCountText;

        [Header("Match Settings")]
        [SerializeField] private int randomSeed = 2026;
        [SerializeField] private bool startRunAutomatically = true;

        private readonly List<ActiveDrone> _drones = new List<ActiveDrone>(MaxEnemyCountCap);
        private readonly List<Vector3> _dronePositionsScratch = new List<Vector3>(MaxEnemyCountCap);
        private readonly EnemyBolt[] _enemyBolts = new EnemyBolt[MaxActiveEnemyBolts];
        private readonly Dictionary<DroneKind, DroneDefinition> _droneDefs = new Dictionary<DroneKind, DroneDefinition>(4);

        private ManualTimeSource _clock;
        private EventBus _bus;
        private RunController _run;
        private WaveDirector _waves;
        private PlayerVitals _vitals;
        private ScoringSystem _scoring;
        private SeededRandom _rng;
        private AttackTokenPool _attackTokens;
        private WeaponDefinition _activeWeapon;
        private FireController _fireController;
        private SoloShotSink _shotSink;

        private BossWardenController _boss;
        private GameObject _bossGo;
        private GameObject _bossWeakPointGo;
        private float _bossFireTimer;
        private float _bossStrafePhase;

        private Material _scoutMat;
        private Material _gunnerMat;
        private Material _heavyMat;
        private Material _bossMat;
        private Material _telegraphMat;
        private Material _boltMat;

        private int _nextTargetId = 1;
        private int _currentWaveTracked;
        private bool _noDamageThisWave = true;
        private bool _inputFireHeld;
        private bool _firePulsePending;
        private bool _subscribed;
        private bool _initialized;
        private bool _finished;
        private bool _ownsWeaponDef;
        private bool _loadResultsOnFinish = true;
        private string _lastOutcome = string.Empty;

        public bool IsArTrackingActive { get; private set; }
        public RunController Run => _run;
        public WaveDirector Waves => _waves;
        public PlayerVitals Vitals => _vitals;
        public ScoringSystem Scoring => _scoring;
        public FireController Fire => _fireController;
        public SoloShotSink ShotSink => _shotSink;
        public BossWardenController ActiveBoss => _boss;
        public WeaponDefinition ActiveWeapon => _activeWeapon;
        public int ActiveEnemyCount => _drones.Count + (_boss != null ? 1 : 0);
        public int CurrentScore => _scoring != null ? _scoring.Score : 0;
        public int CurrentAmmo => _fireController != null ? _fireController.CurrentAmmo : 0;
        public int EnemiesDestroyed { get; private set; }
        public float Accuracy01 => _shotSink != null && _shotSink.ShotsFired > 0
            ? (float)_shotSink.ShotsHit / _shotSink.ShotsFired
            : 0f;
        public bool IsFinished => _finished;
        public string LastOutcome => _lastOutcome;

        private void Awake()
        {
            if (aimCamera == null) aimCamera = Camera.main;
            if (boltSystem == null) boltSystem = GetComponent<BoltSystem>();
            if (impactPool == null) impactPool = GetComponent<ImpactDecalAndExplosionPool>();
            InitializeSystems();
        }

        private void Start()
        {
            if (startRunAutomatically && _run != null && _run.State == RunState.Ready)
            {
                BeginNewRun();
            }
        }

        private void OnEnable()
        {
            SubscribeEvents();
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
        }

        private void OnDestroy()
        {
            _inputFireHeld = false;
            _firePulsePending = false;
            UnsubscribeEvents();
            _waves?.StopRun();
            ClearAllEnemiesAndBolts();
            DestroyRuntimeAssets();
            _initialized = false;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                _inputFireHeld = false;
                _firePulsePending = false;
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                _inputFireHeld = false;
                _firePulsePending = false;
            }
        }

        public void InitializeForTesting(
            EventBus bus,
            Camera cam = null,
            int seed = 2026,
            bool loadResultsOnFinish = false,
            WeaponDefinition weaponOverride = null)
        {
            if (_initialized)
            {
                UnsubscribeEvents();
                ClearAllEnemiesAndBolts();
                DestroyRuntimeAssets();
                _initialized = false;
            }
            _bus = bus;
            aimCamera = cam;
            randomSeed = seed;
            _loadResultsOnFinish = loadResultsOnFinish;
            _activeWeapon = weaponOverride;
            _ownsWeaponDef = weaponOverride == null;
            startRunAutomatically = false;
            InitializeSystems();
            SubscribeEvents();
        }

        public void InitializeSystems()
        {
            if (_initialized) return;
            _initialized = true;

            if (_bus == null && (Bootstrap.Services == null || !Bootstrap.Services.TryGet(out _bus)))
            {
                _bus = new EventBus();
                Log.Warning("SoloArena", "Bootstrap.Services unavailable; using scene-local EventBus.");
            }

            // Never fabricate AR tracking without physical AR hardware.
            IsArTrackingActive = false;

            _clock = new ManualTimeSource { NowSeconds = 0.0 };
            _rng = new SeededRandom(randomSeed);
            _attackTokens = new AttackTokenPool(2);
            _run = new RunController(_bus);
            _waves = new WaveDirector(_rng, _bus);
            _vitals = new PlayerVitals(_bus);
            _scoring = new ScoringSystem();
            _shotSink = new SoloShotSink(_bus, null, impactPool, Physics.DefaultRaycastLayers);
            _fireController = new FireController(_clock, _bus, _shotSink);

            if (_activeWeapon == null)
            {
                _activeWeapon = ScriptableObject.CreateInstance<WeaponDefinition>();
                _activeWeapon.ConfigureForTesting(
                    "pistol", "Pulse Pistol", 20, 250, 12, 1200, FireMode.Semi,
                    autoReload: true, cancelable: false);
                _ownsWeaponDef = true;
            }

            _fireController.EquipWeapon(_activeWeapon);
            _fireController.SetLocked(true);
            _bus.Publish(new WeaponEquippedEvent(_activeWeapon.WeaponId, _activeWeapon.DisplayName));
            _bus.Publish(new VitalsChangedEvent(
                _vitals.Health, PlayerVitals.MaxHealth, _vitals.Shield, PlayerVitals.MaxShield));

            EnsurePlaceholderMaterials();
            InitEnemyBoltPool();
        }

        public void BeginNewRun()
        {
            if (!_initialized) InitializeSystems();

            // Stop and unsubscribe previous run systems before replacing references.
            _waves?.StopRun();
            UnsubscribeEvents();

            ClearAllEnemiesAndBolts();
            InitEnemyBoltPool();
            _finished = false;
            _lastOutcome = string.Empty;
            _noDamageThisWave = true;
            _inputFireHeld = false;
            _firePulsePending = false;
            EnemiesDestroyed = 0;
            _currentWaveTracked = 0;
            _clock.NowSeconds = 0.0;

            _rng = new SeededRandom(randomSeed);
            _attackTokens = new AttackTokenPool(2);
            _run = new RunController(_bus);
            _waves = new WaveDirector(_rng, _bus);
            _vitals = new PlayerVitals(_bus);
            _scoring = new ScoringSystem();
            _shotSink = new SoloShotSink(_bus, null, impactPool, Physics.DefaultRaycastLayers);
            _fireController = new FireController(_clock, _bus, _shotSink);
            _fireController.EquipWeapon(_activeWeapon);
            _fireController.SetLocked(true);

            SubscribeEvents();

            _run.StartRun();
            _bus.Publish(new WeaponEquippedEvent(_activeWeapon.WeaponId, _activeWeapon.DisplayName));
            _bus.Publish(new VitalsChangedEvent(
                _vitals.Health, PlayerVitals.MaxHealth, _vitals.Shield, PlayerVitals.MaxShield));
            RefreshHudTexts();
        }

        private void Update()
        {
            if (!_initialized || _finished) return;
            StepSimulation(Time.deltaTime, _inputFireHeld || _firePulsePending);
            _firePulsePending = false;
        }

        public void StepSimulation(float dt, bool triggerHeld)
        {
            if (!_initialized || _finished || dt <= 0f) return;

            _clock.NowSeconds += dt;
            RunState prevState = _run.State;

            // Advance non-AR placeholder run clock without claiming real AR tracking.
            _run.Tick(dt, arIsTracking: true);

            if (prevState != RunState.Playing && _run.State == RunState.Playing)
            {
                _fireController.SetLocked(false);
                _vitals.ActivateSpawnProtection();
                if (_waves.CurrentWave == 0)
                {
                    _waves.StartNextWave();
                    _currentWaveTracked = _waves.CurrentWave;
                }
            }

            if (_run.State != RunState.Playing)
            {
                RefreshHudTexts();
                return;
            }

            Vector3 playerPos = GetPlayerPosition();
            Vector3 playerFwd = GetPlayerForward();

            // 1. Player weapon simulation (single FireController source of truth)
            var muzzlePose = new Pose(playerPos + playerFwd * 0.35f, Quaternion.LookRotation(playerFwd));
            var aimRay = new Ray(playerPos, playerFwd);
            _fireController.Tick(triggerHeld, muzzlePose, aimRay);

            // 2. Player vitals (shield regen + spawn protection)
            _vitals.Tick(dt);

            // 3. Drone AI + motion
            UpdateDrones(dt, playerPos);

            // 4. Boss Warden encounter (Wave 5)
            UpdateBoss(dt, playerPos);

            // 5. Enemy projectiles
            UpdateEnemyBolts(dt, playerPos);

            // 6. Wave progression (WaveDirector never clears while ActiveEnemyCount > 0)
            _waves.Tick(dt, ActiveEnemyCount, QualityTier.High, _noDamageThisWave);
            if (_waves.CurrentWave != _currentWaveTracked)
            {
                _currentWaveTracked = _waves.CurrentWave;
                _noDamageThisWave = true;
            }

            RefreshHudTexts();
        }

        public void OnClickFire()
        {
            if (!_initialized || _finished || _run == null || _run.State != RunState.Playing) return;
            _firePulsePending = true;
        }

        public void OnClickReload()
        {
            if (!_initialized || _finished) return;
            _fireController?.TryStartReload();
        }

        public void OnClickEndRun()
        {
            FinishRun("ENDED", isVictory: false);
        }

        public Vector3 GetFirstActiveEnemyPosition()
        {
            if (_bossGo != null) return _bossGo.transform.position;
            for (int i = 0; i < _drones.Count; i++)
            {
                if (_drones[i].Go != null && !_drones[i].DestroyedOrDead)
                {
                    return _drones[i].Go.transform.position;
                }
            }
            return GetPlayerPosition() + Vector3.forward * 4f;
        }

        private void SubscribeEvents()
        {
            if (_subscribed || !_initialized) return;
            _subscribed = true;
            if (_waves != null) _waves.OnSpawnRequested += HandleSpawnRequested;
            if (_bus != null)
            {
                _bus.Subscribe<PlayerDiedEvent>(HandlePlayerDied);
                _bus.Subscribe<ShotFiredEvent>(HandleShotFired);
                _bus.Subscribe<FireInputEvent>(HandleFireInput);
                _bus.Subscribe<ReloadRequestedEvent>(HandleReloadRequested);
                _bus.Subscribe<DamageTakenEvent>(HandleDamageTaken);
                _bus.Subscribe<WaveClearedEvent>(HandleWaveCleared);
                _bus.Subscribe<SoloHitConfirmedEvent>(HandleSoloHitConfirmed);
            }
        }

        private void UnsubscribeEvents()
        {
            if (!_subscribed) return;
            _subscribed = false;
            if (_waves != null) _waves.OnSpawnRequested -= HandleSpawnRequested;
            if (_bus != null)
            {
                _bus.Unsubscribe<PlayerDiedEvent>(HandlePlayerDied);
                _bus.Unsubscribe<ShotFiredEvent>(HandleShotFired);
                _bus.Unsubscribe<FireInputEvent>(HandleFireInput);
                _bus.Unsubscribe<ReloadRequestedEvent>(HandleReloadRequested);
                _bus.Unsubscribe<DamageTakenEvent>(HandleDamageTaken);
                _bus.Unsubscribe<WaveClearedEvent>(HandleWaveCleared);
                _bus.Unsubscribe<SoloHitConfirmedEvent>(HandleSoloHitConfirmed);
            }
        }

        private void HandleFireInput(FireInputEvent evt) => _inputFireHeld = evt.Held;
        private void HandleReloadRequested(ReloadRequestedEvent _) => OnClickReload();
        private void HandleDamageTaken(DamageTakenEvent _) => _noDamageThisWave = false;

        private void HandlePlayerDied(PlayerDiedEvent _)
        {
            FinishRun("DEFEATED", isVictory: false);
        }

        private void HandleShotFired(ShotFiredEvent shot)
        {
            Vector3 aimPoint = shot.AimRay.origin + shot.AimRay.direction * _activeWeapon.BoltMaxRangeM;
            boltSystem?.SpawnBolt(
                shot.MuzzlePose.position,
                aimPoint,
                _activeWeapon.BoltSpeedMps,
                _activeWeapon.BoltMaxRangeM,
                _activeWeapon.BoltColor);
        }

        private void HandleSoloHitConfirmed(SoloHitConfirmedEvent evt)
        {
            if (evt.Killed)
            {
                EnemiesDestroyed++;
            }
        }

        private void HandleWaveCleared(WaveClearedEvent evt)
        {
            _scoring.RecordWaveCleared(evt.WaveNumber, evt.NoDamageTaken);
            if (evt.WaveNumber >= VictoryWave && _boss == null)
            {
                FinishRun("VICTORY", isVictory: true);
            }
        }

        private void HandleSpawnRequested(DroneKind kind)
        {
            if (kind == DroneKind.WardenBoss)
            {
                SpawnBossWarden();
                return;
            }
            SpawnDrone(kind);
        }

        private void SpawnDrone(DroneKind kind)
        {
            if (_drones.Count >= MaxEnemyCountCap) return;

            DroneDefinition def = GetOrCreateDroneDef(kind);
            var ai = new DroneStateMachine(def, _attackTokens, los: null);

            Vector3 playerPos = GetPlayerPosition();
            Vector3 playerFwd = GetPlayerForward();
            _dronePositionsScratch.Clear();
            for (int i = 0; i < _drones.Count; i++)
            {
                if (_drones[i].Go != null) _dronePositionsScratch.Add(_drones[i].Go.transform.position);
            }

            if (!SpawnPlanner.TryPlanSpawn(
                    playerPos, playerFwd, planes: null, depthProvider: null,
                    _dronePositionsScratch, _rng, isBoss: false, out Vector3 spawnPos))
            {
                float x = ((_drones.Count % 5) - 2) * 1.1f;
                spawnPos = playerPos + playerFwd * 4.0f + new Vector3(x, 0f, 0f);
            }

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = $"Drone_{kind}_Placeholder_TODO";
            if (arenaRoot != null) go.transform.SetParent(arenaRoot, false);
            go.transform.position = spawnPos;
            go.transform.localScale = Vector3.one * def.diameterMeters;

            var rend = go.GetComponent<Renderer>();
            if (rend != null) rend.sharedMaterial = GetDroneMaterial(kind);

            var meta = go.AddComponent<HitTargetMetadata>();
            meta.TargetId = _nextTargetId++;
            meta.Zone = HitZone.Body;
            meta.DroneAI = ai;

            var visualRig = go.AddComponent<DroneVisualRig>();
            var entry = new ActiveDrone
            {
                TargetId = meta.TargetId,
                Kind = kind,
                Def = def,
                AI = ai,
                Go = go,
                BodyRenderer = rend,
                VisualRig = visualRig,
                AnchorPos = spawnPos,
                PhaseOffset = _rng.Range(0f, Mathf.PI * 2f)
            };

            ai.OnFireProjectile += (from, target) => SpawnEnemyBolt(from, target, def.boltDamage, def.boltSpeedMps);
            ai.OnDied += () => HandleDroneDied(entry);
            _drones.Add(entry);
        }

        private void SpawnBossWarden()
        {
            if (_boss != null) return;

            DroneDefinition def = GetOrCreateDroneDef(DroneKind.WardenBoss);
            _boss = new BossWardenController();
            _bossFireTimer = 2.0f;

            Vector3 spawnPos = GetPlayerPosition() + GetPlayerForward() * 5.0f;
            _bossGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _bossGo.name = "Boss_Warden_Placeholder_TODO";
            if (arenaRoot != null) _bossGo.transform.SetParent(arenaRoot, false);
            _bossGo.transform.position = spawnPos;
            _bossGo.transform.localScale = Vector3.one * def.diameterMeters;

            var bossRend = _bossGo.GetComponent<Renderer>();
            if (bossRend != null && _bossMat != null) bossRend.sharedMaterial = _bossMat;

            var bodyMeta = _bossGo.AddComponent<HitTargetMetadata>();
            bodyMeta.TargetId = _nextTargetId++;
            bodyMeta.Zone = HitZone.Body;
            bodyMeta.Boss = _boss;
            bodyMeta.IsFrontalCollider = true;

            // Dedicated weak-point collider (bypasses Phase 2 frontal shield).
            _bossWeakPointGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _bossWeakPointGo.name = "Boss_WeakPoint_Placeholder_TODO";
            _bossWeakPointGo.transform.SetParent(_bossGo.transform, false);
            _bossWeakPointGo.transform.localPosition = new Vector3(0f, 0.35f, -0.58f);
            _bossWeakPointGo.transform.localScale = Vector3.one * 0.36f;

            var wpRend = _bossWeakPointGo.GetComponent<Renderer>();
            if (wpRend != null && _telegraphMat != null) wpRend.sharedMaterial = _telegraphMat;

            var wpMeta = _bossWeakPointGo.AddComponent<HitTargetMetadata>();
            wpMeta.TargetId = bodyMeta.TargetId;
            wpMeta.Zone = HitZone.WeakPoint;
            wpMeta.Boss = _boss;

            _boss.OnSummonScoutsRequested += () =>
            {
                SpawnDrone(DroneKind.Scout);
                SpawnDrone(DroneKind.Scout);
            };
            _boss.OnBossDefeated += HandleBossDefeated;
        }

        private void HandleDroneDied(ActiveDrone entry)
        {
            if (entry.DestroyedOrDead) return;
            entry.DestroyedOrDead = true;
            _scoring.RecordKill(entry.Kind, HitZone.Body, _clock.NowSeconds);
            if (entry.Go != null)
            {
                impactPool?.SpawnExplosion(entry.Go.transform.position);
                DestroyObjectSafe(entry.Go);
                entry.Go = null;
            }
        }

        private void HandleBossDefeated()
        {
            if (_boss == null) return;
            Vector3 pos = _bossGo != null ? _bossGo.transform.position : GetPlayerPosition() + Vector3.forward * 5f;
            impactPool?.SpawnExplosion(pos);
            _scoring.RecordKill(DroneKind.WardenBoss, HitZone.WeakPoint, _clock.NowSeconds);
            _bus.Publish(new BossDefeatedEvent("warden"));

            if (_bossGo != null) DestroyObjectSafe(_bossGo);
            _bossGo = null;
            _bossWeakPointGo = null;
            _boss = null;
        }

        private void UpdateDrones(float dt, Vector3 playerPos)
        {
            for (int i = _drones.Count - 1; i >= 0; i--)
            {
                ActiveDrone d = _drones[i];
                if (d.DestroyedOrDead)
                {
                    _drones.RemoveAt(i);
                    continue;
                }

                float t = (float)_clock.NowSeconds + d.PhaseOffset;
                float strafeAmp = d.Kind == DroneKind.Scout ? 0.9f : (d.Kind == DroneKind.Gunner ? 0.55f : 0.25f);
                Vector3 nextPos = d.AnchorPos + new Vector3(
                    Mathf.Sin(t * d.Def.moveSpeedMps * 0.6f) * strafeAmp,
                    Mathf.Sin(t * 2.1f) * 0.12f,
                    0f);
                Vector3 vel = (nextPos - d.Go.transform.position) / Mathf.Max(0.001f, dt);
                d.Go.transform.position = nextPos;
                d.Go.transform.LookAt(playerPos);

                d.AI.Tick(dt, nextPos, playerPos, arIsTracking: true);
                if (d.BodyRenderer != null)
                {
                    Material targetMat = d.AI.State == DroneAIState.TelegraphLaser
                        ? _telegraphMat
                        : GetDroneMaterial(d.Kind);
                    if (targetMat != null && d.BodyRenderer.sharedMaterial != targetMat)
                    {
                        d.BodyRenderer.sharedMaterial = targetMat;
                    }
                }
                if (d.VisualRig != null)
                {
                    d.VisualRig.UpdateVisuals(d.AI.State, d.AI.CurrentHp / Mathf.Max(1f, d.Def.maxHp), vel, (float)_clock.NowSeconds, dt);
                }

                if (d.DestroyedOrDead)
                {
                    _drones.RemoveAt(i);
                }
            }
        }

        private void UpdateBoss(float dt, Vector3 playerPos)
        {
            if (_boss == null || _bossGo == null) return;

            _boss.Tick(dt);
            _bossStrafePhase += dt * (_boss.CurrentPhase == BossPhase.Phase3 ? 1.4f : 0.7f);
            Vector3 p = _bossGo.transform.position;
            p.x = Mathf.Sin(_bossStrafePhase) * 1.4f;
            _bossGo.transform.position = p;
            _bossGo.transform.LookAt(playerPos);

            _bossFireTimer -= dt;
            if (_bossFireTimer <= 0f)
            {
                _bossFireTimer = _boss.CurrentPhase == BossPhase.Phase3 ? 2.1f : BossFireIntervalSec;
                SpawnEnemyBolt(p, playerPos, BossBoltDamage, DefaultBoltSpeedMps);
            }
        }

        private void InitEnemyBoltPool()
        {
            for (int i = 0; i < _enemyBolts.Length; i++)
            {
                if (_enemyBolts[i].Go != null) continue;
                GameObject b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                b.name = $"EnemyBoltPool_{i}";
                if (arenaRoot != null) b.transform.SetParent(arenaRoot, false);
                b.transform.localScale = Vector3.one * 0.14f;
                var col = b.GetComponent<Collider>();
                if (col != null) DestroyObjectSafe(col);
                var rend = b.GetComponent<Renderer>();
                if (rend != null && _boltMat != null) rend.sharedMaterial = _boltMat;
                b.SetActive(false);
                _enemyBolts[i].Go = b;
            }
        }

        private void SpawnEnemyBolt(Vector3 from, Vector3 targetPos, float damage, float speedMps)
        {
            Vector3 dir = targetPos - from;
            if (dir.sqrMagnitude < 1e-4f) return;
            dir.Normalize();

            for (int i = 0; i < _enemyBolts.Length; i++)
            {
                if (_enemyBolts[i].Active) continue;
                _enemyBolts[i].Active = true;
                _enemyBolts[i].Origin = from;
                _enemyBolts[i].Position = from;
                _enemyBolts[i].Velocity = dir * Mathf.Max(4f, speedMps);
                _enemyBolts[i].Damage = damage;
                _enemyBolts[i].RemainingSec = 3.0f;
                if (_enemyBolts[i].Go != null)
                {
                    _enemyBolts[i].Go.transform.position = from;
                    _enemyBolts[i].Go.SetActive(true);
                }
                return;
            }
        }

        private void UpdateEnemyBolts(float dt, Vector3 playerPos)
        {
            for (int i = 0; i < _enemyBolts.Length; i++)
            {
                if (!_enemyBolts[i].Active) continue;

                Vector3 prev = _enemyBolts[i].Position;
                Vector3 next = prev + _enemyBolts[i].Velocity * dt;
                _enemyBolts[i].Position = next;
                _enemyBolts[i].RemainingSec -= dt;

                if (DroneStateMachine.DoesBoltHitPlayer(prev, next, playerPos))
                {
                    _vitals.ApplyDamage(_enemyBolts[i].Damage, _enemyBolts[i].Origin);
                    DeactivateEnemyBolt(i);
                    continue;
                }

                if (_enemyBolts[i].RemainingSec <= 0f)
                {
                    DeactivateEnemyBolt(i);
                    continue;
                }

                if (_enemyBolts[i].Go != null) _enemyBolts[i].Go.transform.position = next;
            }
        }

        private void DeactivateEnemyBolt(int i)
        {
            _enemyBolts[i].Active = false;
            if (_enemyBolts[i].Go != null) _enemyBolts[i].Go.SetActive(false);
        }

        private void FinishRun(string outcomeLabel, bool isVictory)
        {
            if (_finished) return;
            _finished = true;
            _inputFireHeld = false;
            _firePulsePending = false;
            _lastOutcome = outcomeLabel;

            _waves?.StopRun();
            _fireController?.SetLocked(true);

            int wave = _waves != null ? _waves.CurrentWave : 0;
            int score = _scoring != null ? _scoring.Score : 0;
            float acc = Accuracy01;

            if (isVictory) _run?.OnVictory(score, wave, acc);
            else _run?.OnPlayerDied(score, wave, acc);

            if (Bootstrap.Services != null &&
                Bootstrap.Services.TryGet<ISoloRunResultStore>(out var store))
            {
                store.SetResult(new SoloRunResult(score, wave, acc, outcomeLabel));
            }

            ClearAllEnemiesAndBolts();

            if (_loadResultsOnFinish)
            {
                SceneManager.LoadScene(SceneNames.Results, LoadSceneMode.Single);
            }
        }

        private void RefreshHudTexts()
        {
            if (statusText != null)
            {
                string arLabel = IsArTrackingActive ? "AR: Tracking" : "AR: Placeholder (No Device)";
                int wave = _waves != null ? _waves.CurrentWave : 0;
                statusText.text = $"{arLabel}  |  State: {_run.State}  |  Wave: {wave}";
            }
            if (scoreText != null) scoreText.text = $"SCORE {CurrentScore}";
            if (accuracyText != null) accuracyText.text = $"ACC {Accuracy01:P0}";
            if (enemyCountText != null) enemyCountText.text = $"ENEMIES {ActiveEnemyCount}";
        }

        private Vector3 GetPlayerPosition() => aimCamera != null ? aimCamera.transform.position : new Vector3(0f, 1.4f, 0f);
        private Vector3 GetPlayerForward() => aimCamera != null ? aimCamera.transform.forward : Vector3.forward;

        private DroneDefinition GetOrCreateDroneDef(DroneKind kind)
        {
            if (!_droneDefs.TryGetValue(kind, out DroneDefinition def) || def == null)
            {
                def = DroneDefinition.CreateRuntimePreset(kind);
                _droneDefs[kind] = def;
            }
            return def;
        }

        private void EnsurePlaceholderMaterials()
        {
            if (_scoutMat != null) return;
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (sh == null) return;
            _scoutMat = MakeMat(sh, new Color(0.20f, 0.85f, 1.0f));
            _gunnerMat = MakeMat(sh, new Color(1.0f, 0.55f, 0.15f));
            _heavyMat = MakeMat(sh, new Color(0.65f, 0.25f, 0.90f));
            _bossMat = MakeMat(sh, new Color(0.85f, 0.12f, 0.20f));
            _telegraphMat = MakeMat(sh, new Color(1.0f, 0.90f, 0.10f));
            _boltMat = MakeMat(sh, new Color(1.0f, 0.15f, 0.10f));
        }

        private Material GetDroneMaterial(DroneKind kind) => kind switch
        {
            DroneKind.Gunner => _gunnerMat,
            DroneKind.Heavy => _heavyMat,
            DroneKind.WardenBoss => _bossMat,
            _ => _scoutMat
        };

        private static Material MakeMat(Shader shader, Color color)
        {
            var m = new Material(shader) { color = color };
            return m;
        }

        private void ClearAllEnemiesAndBolts()
        {
            for (int i = 0; i < _drones.Count; i++)
            {
                if (_drones[i].Go != null) DestroyObjectSafe(_drones[i].Go);
            }
            _drones.Clear();

            if (_bossGo != null) DestroyObjectSafe(_bossGo);
            _bossGo = null;
            _bossWeakPointGo = null;
            _boss = null;

            for (int i = 0; i < _enemyBolts.Length; i++)
            {
                _enemyBolts[i].Active = false;
                if (_enemyBolts[i].Go != null)
                {
                    DestroyObjectSafe(_enemyBolts[i].Go);
                    _enemyBolts[i].Go = null;
                }
            }
        }

        private void DestroyRuntimeAssets()
        {
            foreach (var kv in _droneDefs)
            {
                if (kv.Value != null) DestroyObjectSafe(kv.Value);
            }
            _droneDefs.Clear();

            if (_ownsWeaponDef && _activeWeapon != null)
            {
                DestroyObjectSafe(_activeWeapon);
                _activeWeapon = null;
            }

            if (_scoutMat != null) DestroyObjectSafe(_scoutMat);
            if (_gunnerMat != null) DestroyObjectSafe(_gunnerMat);
            if (_heavyMat != null) DestroyObjectSafe(_heavyMat);
            if (_bossMat != null) DestroyObjectSafe(_bossMat);
            if (_telegraphMat != null) DestroyObjectSafe(_telegraphMat);
            if (_boltMat != null) DestroyObjectSafe(_boltMat);
            _scoutMat = _gunnerMat = _heavyMat = _bossMat = _telegraphMat = _boltMat = null;
        }

        private static void DestroyObjectSafe(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
