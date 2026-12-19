using System;
using LightWars.Core;
using Unity.Profiling;
using UnityEngine;

namespace LightWars.Combat.Solo
{
    public enum DroneAIState
    {
        Spawning = 0,
        Patrol = 1,
        Strafe = 2,
        TelegraphLaser = 3,
        Fire = 4,
        Evade = 5,
        Dying = 6,
        Dead = 7
    }

    public sealed class AttackTokenPool
    {
        public int MaxTokens { get; }
        public int ActiveTokens { get; private set; }

        public AttackTokenPool(int maxTokens = 2) { MaxTokens = Math.Max(1, maxTokens); }
        public bool TryAcquire()
        {
            if (ActiveTokens >= MaxTokens) return false;
            ActiveTokens++;
            return true;
        }
        public void Release() { if (ActiveTokens > 0) ActiveTokens--; }
    }

    /// <summary>
    /// Pure-C# drone AI state machine with non-negotiable fairness rules:
    /// telegraph >= 0.5s, max 2 simultaneous telegraphs, pauses when AR tracking != Tracking,
    /// target locks at telegraph end (no leading), slow 9 m/s bolt, and evade cooldown.
    /// </summary>
    public sealed class DroneStateMachine
    {
        public static readonly ProfilerMarker TickMarker = new ProfilerMarker("LightWars.DroneAI.Tick");

        public const float MinFairTelegraphSec = 0.5f;
        public const float SpawnDurationSec = 0.4f;
        public const float EvadeDurationSec = 0.6f;
        public const float EvadeCooldownSec = 2.0f;
        public const float PlayerHitRadiusM = 0.35f;

        private readonly DroneDefinition _def;
        private readonly AttackTokenPool _tokens;
        private readonly ILineOfSight _los;

        private float _stateTimer;
        private float _fireCooldownTimer;
        private float _evadeCooldownTimer;
        private bool _hasToken;
        private Vector3 _lockedTargetPos;

        public DroneAIState State { get; private set; } = DroneAIState.Spawning;
        public float CurrentHp { get; private set; }
        public bool IsInvulnerable => State == DroneAIState.Spawning || State == DroneAIState.Dying || State == DroneAIState.Dead;
        public Vector3 LockedTargetPosition => _lockedTargetPos;

        public event Action<Vector3, Vector3> OnFireProjectile;
        public event Action OnTelegraphStarted;
        public event Action OnDied;

        public DroneStateMachine(DroneDefinition def, AttackTokenPool tokens, ILineOfSight los, float telegraphScale = 1.0f)
        {
            _def = def;
            _tokens = tokens;
            _los = los;
            CurrentHp = def.maxHp;
            _stateTimer = SpawnDurationSec;
            _fireCooldownTimer = def.fireIntervalMinSec;
            TelegraphDurationSec = Math.Max(MinFairTelegraphSec, def.telegraphDurationSec * telegraphScale);
        }

        public float TelegraphDurationSec { get; }

        public bool TryTransitionTo(DroneAIState next)
        {
            if (State == DroneAIState.Dead) return false;
            if (State == DroneAIState.Dying && next != DroneAIState.Dead) return false;
            if (State == DroneAIState.Spawning && next != DroneAIState.Patrol && next != DroneAIState.Dying) return false;

            if (_hasToken && next != DroneAIState.TelegraphLaser)
            {
                _tokens?.Release();
                _hasToken = false;
            }

            State = next;
            return true;
        }

        public bool ApplyDamage(float amount)
        {
            if (IsInvulnerable || amount <= 0f) return false;
            CurrentHp = Math.Max(0f, CurrentHp - amount);
            if (CurrentHp <= 0f)
            {
                TryTransitionTo(DroneAIState.Dying);
                _stateTimer = 0.5f;
                return true;
            }

            TryTriggerEvade();
            return false;
        }

        public bool TryTriggerEvade()
        {
            if (State != DroneAIState.Patrol && State != DroneAIState.Strafe) return false;
            if (_evadeCooldownTimer > 0f) return false;
            _evadeCooldownTimer = EvadeCooldownSec;
            _stateTimer = EvadeDurationSec;
            return TryTransitionTo(DroneAIState.Evade);
        }

        public void Tick(float dt, Vector3 dronePos, Vector3 playerPos, bool arIsTracking)
        {
            using (TickMarker.Auto())
            {
                if (State == DroneAIState.Dead || dt <= 0f) return;

                if (State == DroneAIState.Dying)
                {
                    _stateTimer -= dt;
                    if (_stateTimer <= 0f)
                    {
                        TryTransitionTo(DroneAIState.Dead);
                        OnDied?.Invoke();
                    }
                    return;
                }

                // Pause all combat AI and timers when AR tracking is Limited or Lost
                if (!arIsTracking) return;

                if (_evadeCooldownTimer > 0f) _evadeCooldownTimer = Math.Max(0f, _evadeCooldownTimer - dt);
                if (_fireCooldownTimer > 0f) _fireCooldownTimer = Math.Max(0f, _fireCooldownTimer - dt);

                _stateTimer -= dt;
                switch (State)
                {
                    case DroneAIState.Spawning:
                        if (_stateTimer <= 0f)
                        {
                            TryTransitionTo(DroneAIState.Patrol);
                            _stateTimer = 1.5f;
                        }
                        break;

                    case DroneAIState.Patrol:
                        if (_stateTimer <= 0f)
                        {
                            TryTransitionTo(DroneAIState.Strafe);
                            _stateTimer = 2.5f;
                        }
                        break;

                    case DroneAIState.Strafe:
                        if (_fireCooldownTimer <= 0f &&
                            (_los == null || _los.HasClearLineOfSight(dronePos, playerPos)) &&
                            (_tokens == null || _tokens.TryAcquire()))
                        {
                            _hasToken = _tokens != null;
                            TryTransitionTo(DroneAIState.TelegraphLaser);
                            _stateTimer = TelegraphDurationSec;
                            OnTelegraphStarted?.Invoke();
                        }
                        break;

                    case DroneAIState.TelegraphLaser:
                        if (_stateTimer <= 0f)
                        {
                            // Lock player's current position at telegraph END (zero prediction/leading)
                            _lockedTargetPos = playerPos;
                            TryTransitionTo(DroneAIState.Fire);
                            OnFireProjectile?.Invoke(dronePos, _lockedTargetPos);
                            _fireCooldownTimer = _def.fireIntervalMinSec;
                            TryTransitionTo(DroneAIState.Strafe);
                            _stateTimer = 2.0f;
                        }
                        break;

                    case DroneAIState.Evade:
                        if (_stateTimer <= 0f)
                        {
                            TryTransitionTo(DroneAIState.Strafe);
                            _stateTimer = 2.0f;
                        }
                        break;
                }
            }
        }

        public static bool DoesBoltHitPlayer(Vector3 boltPrev, Vector3 boltNext, Vector3 playerPos)
        {
            Vector3 seg = boltNext - boltPrev;
            float lenSq = seg.sqrMagnitude;
            if (lenSq < 1e-6f) return Vector3.Distance(boltNext, playerPos) <= PlayerHitRadiusM;
            float t = Mathf.Clamp01(Vector3.Dot(playerPos - boltPrev, seg) / lenSq);
            Vector3 closest = boltPrev + seg * t;
            return Vector3.Distance(closest, playerPos) <= PlayerHitRadiusM;
        }
    }
}
