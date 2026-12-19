using System;
using UnityEngine;

namespace LightWars.Combat.Solo
{
    public enum BossPhase
    {
        Phase1 = 1,
        Phase2 = 2,
        Phase3 = 3
    }

    /// <summary>
    /// 3-phase "Warden" boss (1.2 m, 1500 HP):
    /// Phase 1 (100-66%): slow strafe, weak point exposed only while charging.
    /// Phase 2 (66-33%): frontal shield (immune except weak point), summons 2 Scouts.
    /// Phase 3 (33-0%): enraged, shorter telegraphs (>= 0.5s), weak point permanently exposed & moving.
    /// </summary>
    public sealed class BossWardenController
    {
        public const float TotalMaxHp = 1500f;
        public const float TransitionInvulnSec = 1.5f;

        private float _invulnTimer;

        public float CurrentHp { get; private set; } = TotalMaxHp;
        public BossPhase CurrentPhase { get; private set; } = BossPhase.Phase1;
        public bool IsInvulnerable => _invulnTimer > 0f;
        public bool IsFrontalShieldActive => CurrentPhase == BossPhase.Phase2;

        public event Action<BossPhase> OnPhaseChanged;
        public event Action OnSummonScoutsRequested;
        public event Action OnBossDefeated;

        public void Tick(float dt)
        {
            if (_invulnTimer > 0f) _invulnTimer = Mathf.Max(0f, _invulnTimer - dt);
        }

        public bool IsWeakPointExposed(bool isChargingTelegraph)
        {
            if (CurrentPhase == BossPhase.Phase3) return true;
            if (CurrentPhase == BossPhase.Phase1) return isChargingTelegraph;
            return true; // Phase 2 weak point bypasses frontal shield
        }

        public bool ApplyDamage(float rawDamage, bool hitWeakPoint, bool isFrontalHit)
        {
            if (CurrentHp <= 0f || IsInvulnerable || rawDamage <= 0f) return false;
            if (IsFrontalShieldActive && isFrontalHit && !hitWeakPoint) return false;

            // Apply full threshold-crossing hit damage before starting transition invulnerability
            CurrentHp = Mathf.Max(0f, CurrentHp - rawDamage);

            float ratio = CurrentHp / TotalMaxHp;
            if (CurrentHp <= 0f)
            {
                OnBossDefeated?.Invoke();
                return true;
            }

            if (CurrentPhase == BossPhase.Phase1 && ratio <= 0.66f)
            {
                CurrentPhase = BossPhase.Phase2;
                _invulnTimer = TransitionInvulnSec;
                OnPhaseChanged?.Invoke(BossPhase.Phase2);
                OnSummonScoutsRequested?.Invoke();
            }
            else if (CurrentPhase == BossPhase.Phase2 && ratio <= 0.33f)
            {
                CurrentPhase = BossPhase.Phase3;
                _invulnTimer = TransitionInvulnSec;
                OnPhaseChanged?.Invoke(BossPhase.Phase3);
            }

            return false;
        }
    }
}
