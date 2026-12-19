using UnityEngine;

namespace LightWars.Combat.Solo
{
    public enum DroneKind
    {
        Scout = 0,
        Gunner = 1,
        Heavy = 2,
        WardenBoss = 3
    }

    [CreateAssetMenu(fileName = "DroneDefinition", menuName = "LightWars/Solo/Drone Definition")]
    public sealed class DroneDefinition : ScriptableObject
    {
        public DroneKind kind = DroneKind.Scout;
        public float diameterMeters = 0.30f;
        public float maxHp = 30f;
        public float moveSpeedMps = 2.2f;
        public float boltDamage = 5f;
        public float boltSpeedMps = 9.0f;
        public float fireIntervalMinSec = 4.0f;
        public float fireIntervalMaxSec = 6.0f;
        public float telegraphDurationSec = 0.9f;
        public int waveCost = 1;
        public int scoreValue = 100;

        public static DroneDefinition CreateRuntimePreset(DroneKind kind)
        {
            var d = CreateInstance<DroneDefinition>();
            d.kind = kind;
            switch (kind)
            {
                case DroneKind.Scout:
                    d.diameterMeters = 0.30f; d.maxHp = 30f; d.moveSpeedMps = 2.2f;
                    d.boltDamage = 5f; d.telegraphDurationSec = 0.9f; d.waveCost = 1; d.scoreValue = 100;
                    break;
                case DroneKind.Gunner:
                    d.diameterMeters = 0.45f; d.maxHp = 60f; d.moveSpeedMps = 1.4f;
                    d.boltDamage = 10f; d.telegraphDurationSec = 0.9f; d.waveCost = 2; d.scoreValue = 200;
                    break;
                case DroneKind.Heavy:
                    d.diameterMeters = 0.60f; d.maxHp = 120f; d.moveSpeedMps = 0.9f;
                    d.boltDamage = 20f; d.telegraphDurationSec = 1.1f; d.waveCost = 4; d.scoreValue = 400;
                    break;
                case DroneKind.WardenBoss:
                    d.diameterMeters = 1.20f; d.maxHp = 1500f; d.moveSpeedMps = 1.1f;
                    d.boltDamage = 18f; d.telegraphDurationSec = 1.0f; d.waveCost = 0; d.scoreValue = 5000;
                    break;
            }
            return d;
        }
    }
}
