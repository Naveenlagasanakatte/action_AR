using UnityEngine;

namespace LightWars.Core
{
    public enum RunState
    {
        Ready = 0,
        Countdown = 1,
        Playing = 2,
        Paused = 3,
        GameOver = 4,
        Summary = 5
    }

    public readonly struct WaveStartedEvent
    {
        public readonly int WaveNumber;
        public WaveStartedEvent(int waveNumber) { WaveNumber = waveNumber; }
    }

    public readonly struct WaveClearedEvent
    {
        public readonly int WaveNumber;
        public readonly bool NoDamageTaken;
        public WaveClearedEvent(int waveNumber, bool noDamageTaken)
        {
            WaveNumber = waveNumber;
            NoDamageTaken = noDamageTaken;
        }
    }

    public readonly struct BossSpawnedEvent
    {
        public readonly string BossId;
        public readonly float MaxHp;
        public BossSpawnedEvent(string bossId, float maxHp) { BossId = bossId; BossId ??= "warden"; MaxHp = maxHp; }
    }

    public readonly struct BossDefeatedEvent
    {
        public readonly string BossId;
        public BossDefeatedEvent(string bossId) { BossId = bossId; }
    }

    public readonly struct RunEndedEvent
    {
        public readonly int FinalScore;
        public readonly int WaveReached;
        public readonly float Accuracy01;
        public RunEndedEvent(int finalScore, int waveReached, float accuracy01)
        {
            FinalScore = finalScore;
            WaveReached = waveReached;
            Accuracy01 = accuracy01;
        }
    }

    public readonly struct VitalsChangedEvent
    {
        public readonly float Health;
        public readonly float MaxHealth;
        public readonly float Shield;
        public readonly float MaxShield;
        public VitalsChangedEvent(float health, float maxHealth, float shield, float maxShield)
        {
            Health = health;
            MaxHealth = maxHealth;
            Shield = shield;
            MaxShield = maxShield;
        }
    }

    public readonly struct DamageTakenEvent
    {
        public readonly float Amount;
        public readonly Vector3 SourceWorldPos;
        public DamageTakenEvent(float amount, Vector3 sourceWorldPos)
        {
            Amount = amount;
            SourceWorldPos = sourceWorldPos;
        }
    }

    public readonly struct PlayerDiedEvent { }

    public readonly struct LowHealthEvent
    {
        public readonly bool IsLowHealth;
        public LowHealthEvent(bool isLowHealth) { IsLowHealth = isLowHealth; }
    }

    public readonly struct RunStateChangedEvent
    {
        public readonly RunState State;
        public readonly string PauseReason;
        public RunStateChangedEvent(RunState state, string pauseReason = "")
        {
            State = state;
            PauseReason = pauseReason ?? string.Empty;
        }
    }

    public readonly struct IncomingThreatArrowEvent
    {
        public readonly bool Active;
        public readonly float RelativeAngleDeg;
        public IncomingThreatArrowEvent(bool active, float relativeAngleDeg)
        {
            Active = active;
            RelativeAngleDeg = relativeAngleDeg;
        }
    }

    public readonly struct SoloHitConfirmedEvent
    {
        public readonly HitZone Zone;
        public readonly int TargetId;
        public readonly int Damage;
        public readonly bool Killed;
        public SoloHitConfirmedEvent(HitZone zone, int targetId, int damage, bool killed)
        {
            Zone = zone;
            TargetId = targetId;
            Damage = damage;
            Killed = killed;
        }
    }
}
