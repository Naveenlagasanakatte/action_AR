using LightWars.Core;
using UnityEngine;

namespace LightWars.Combat
{
    [CreateAssetMenu(menuName = "LightWars/Combat/Tactical Item Definition", fileName = "TacticalItemDefinition")]
    public sealed class TacticalItemDefinition : ScriptableObject
    {
        public TacticalItemType itemType = TacticalItemType.EmpGrenade;
        public string itemId = "emp_grenade";
        public string displayName = "EMP Grenade";
        [Min(1f)] public float cooldownSeconds = 12f;
        [Min(0f)] public float effectRadiusMeters = 4f;
        [Min(0f)] public float durationSeconds = 3f;
        [Min(0)] public int damage = 35;
        [Min(0)] public int shieldAmount = 50;
        [Min(0f)] public float projectileSpeedMps = 14f;
        [Min(1)] public int maxCharges = 3;
    }
}
