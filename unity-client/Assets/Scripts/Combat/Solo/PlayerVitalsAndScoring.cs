using System;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Combat.Solo
{
    /// <summary>
    /// Pure-C# player vitals: 100 HP, 50 Shield, 8/s shield regen after 4s without damage,
    /// shield-first damage with overflow, overkill-safe, 2s spawn protection, and LowHealth (<25%).
    /// </summary>
    public sealed class PlayerVitals
    {
        public const float MaxHealth = 100f;
        public const float MaxShield = 50f;
        public const float ShieldRegenPerSec = 8f;
        public const float ShieldRegenDelaySec = 4f;
        public const float SpawnProtectionSec = 2f;

        private readonly EventBus _bus;
        private float _timeSinceDamageSec = ShieldRegenDelaySec;
        private float _spawnProtectTimer;
        private bool _wasLowHealth;

        public float Health { get; private set; } = MaxHealth;
        public float Shield { get; private set; } = MaxShield;
        public bool IsDead => Health <= 0f;

        public PlayerVitals(EventBus bus) { _bus = bus; }

        public void ActivateSpawnProtection(float durationSec = SpawnProtectionSec)
        {
            _spawnProtectTimer = Math.Max(0f, durationSec);
        }

        public void Tick(float dt)
        {
            if (IsDead || dt <= 0f) return;
            if (_spawnProtectTimer > 0f) _spawnProtectTimer = Math.Max(0f, _spawnProtectTimer - dt);

            _timeSinceDamageSec += dt;
            if (_timeSinceDamageSec >= ShieldRegenDelaySec && Shield < MaxShield)
            {
                Shield = Math.Min(MaxShield, Shield + ShieldRegenPerSec * dt);
                _bus?.Publish(new VitalsChangedEvent(Health, MaxHealth, Shield, MaxShield));
            }
        }

        public float ApplyDamage(float amount, Vector3 sourceWorldPos)
        {
            if (IsDead || _spawnProtectTimer > 0f || amount <= 0f) return 0f;

            _timeSinceDamageSec = 0f;
            float remaining = amount;

            if (Shield > 0f)
            {
                float absorbed = Math.Min(Shield, remaining);
                Shield -= absorbed;
                remaining -= absorbed;
            }

            float healthLost = Math.Min(Health, remaining);
            Health = Math.Max(0f, Health - remaining);

            _bus?.Publish(new DamageTakenEvent(amount, sourceWorldPos));
            _bus?.Publish(new VitalsChangedEvent(Health, MaxHealth, Shield, MaxShield));

            bool isLow = Health > 0f && Health < (MaxHealth * 0.25f);
            if (isLow != _wasLowHealth)
            {
                _wasLowHealth = isLow;
                _bus?.Publish(new LowHealthEvent(isLow));
            }

            if (Health <= 0f)
            {
                _bus?.Publish(new PlayerDiedEvent());
            }

            return healthLost;
        }
    }

    /// <summary>
    /// Solo scoring: Scout 100, Gunner 200, Heavy 400, Boss 5000; Head x1.5, WeakPoint x2;
    /// 3s kill combo (+0.1 up to x3.0); wave clear 100*w; no-damage bonus 500; local PlayerPrefs high score.
    /// </summary>
    public sealed class ScoringSystem
    {
        private const string HighScoreKey = "lw_solo_highscore";

        private double _lastKillTime = -10.0;
        public int Score { get; private set; }
        public int Kills { get; private set; }
        public float ComboMultiplier { get; private set; } = 1.0f;

        public static int GetBasePoints(DroneKind kind) => kind switch
        {
            DroneKind.Scout => 100,
            DroneKind.Gunner => 200,
            DroneKind.Heavy => 400,
            DroneKind.WardenBoss => 5000,
            _ => 100
        };

        public int RecordKill(DroneKind kind, HitZone zone, double nowSeconds)
        {
            if (nowSeconds - _lastKillTime <= 3.0)
            {
                ComboMultiplier = Math.Min(3.0f, ComboMultiplier + 0.1f);
            }
            else
            {
                ComboMultiplier = 1.0f;
            }
            _lastKillTime = nowSeconds;

            float zoneMult = zone == HitZone.WeakPoint ? 2.0f : (zone == HitZone.HeadCore ? 1.5f : 1.0f);
            int pts = Mathf.RoundToInt(GetBasePoints(kind) * zoneMult * ComboMultiplier);
            Score += pts;
            Kills++;
            return pts;
        }

        public void RecordWaveCleared(int wave, bool noDamage)
        {
            Score += 100 * wave;
            if (noDamage) Score += 500;
        }

        public int SaveHighScoreIfBest()
        {
            int best = PlayerPrefs.GetInt(HighScoreKey, 0);
            if (Score > best)
            {
                PlayerPrefs.SetInt(HighScoreKey, Score);
                best = Score;
            }
            return best;
        }
    }
}
