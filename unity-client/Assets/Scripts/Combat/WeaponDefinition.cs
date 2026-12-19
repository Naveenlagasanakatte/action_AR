using System;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Combat
{
    public enum FireMode
    {
        Semi = 0,
        Auto = 1
    }

    [Serializable]
    public struct WeaponCatalogEntry
    {
        public string weaponId;
        public string displayName;
        public int damage;
        public int fireRateMs;
        public int magSize;
        public int reloadMs;
        public int unlockLevel;
    }

    [CreateAssetMenu(fileName = "WeaponDefinition", menuName = "LightWars/Combat/Weapon Definition")]
    public sealed class WeaponDefinition : ScriptableObject
    {
        [Header("A) Server-Mirrored Fields (weapon_catalog.json)")]
        [SerializeField] private string weaponId = "pistol";
        [SerializeField] private string displayName = "Pulse Pistol";
        [SerializeField] private int damage = 20;
        [SerializeField] private int fireRateMs = 250;
        [SerializeField] private int magSize = 12;
        [SerializeField] private int reloadMs = 1200;
        [SerializeField] private int unlockLevel = 1;

        [Header("B) Client-Only Feel & VFX")]
        [SerializeField] private FireMode fireMode = FireMode.Semi;
        [SerializeField] private float spreadBaseDeg = 0.4f;
        [SerializeField] private float spreadPerShotDeg = 0.8f;
        [SerializeField] private float spreadRecoveryDegPerSec = 4.0f;
        [SerializeField] private float spreadMaxDeg = 4.5f;
        [SerializeField] private Vector3 recoilPositionKick = new Vector3(0f, 0.006f, -0.032f);
        [SerializeField] private Vector3 recoilRotationKick = new Vector3(-4.5f, 0.6f, 0f);
        [SerializeField] private float boltSpeedMps = 50f;
        [SerializeField] private float boltMaxRangeM = 35f;
        [ColorUsage(true, true)]
        [SerializeField] private Color boltColor = new Color(0.2f, 2.5f, 4.0f, 1f);
        [SerializeField] private float muzzleFlashScale = 1.0f;
        [SerializeField] private HapticProfile hapticProfile;
        [SerializeField] private AudioClip[] transientClips;
        [SerializeField] private AudioClip[] bodyClips;
        [SerializeField] private AudioClip[] tailClips;
        [SerializeField] private bool autoReloadOnEmpty = true;
        [SerializeField] private bool reloadCancelable;

        public string WeaponId => weaponId;
        public string DisplayName => displayName;
        public int Damage => damage;
        public int FireRateMs => fireRateMs;
        public int MagSize => magSize;
        public int ReloadMs => reloadMs;
        public int UnlockLevel => unlockLevel;

        public FireMode FireMode => fireMode;
        public float SpreadBaseDeg => spreadBaseDeg;
        public float SpreadPerShotDeg => spreadPerShotDeg;
        public float SpreadRecoveryDegPerSec => spreadRecoveryDegPerSec;
        public float SpreadMaxDeg => spreadMaxDeg;
        public Vector3 RecoilPositionKick => recoilPositionKick;
        public Vector3 RecoilRotationKick => recoilRotationKick;
        public float BoltSpeedMps => boltSpeedMps;
        public float BoltMaxRangeM => boltMaxRangeM;
        public Color BoltColor => boltColor;
        public float MuzzleFlashScale => muzzleFlashScale;
        public HapticProfile HapticProfile => hapticProfile;
        public AudioClip[] TransientClips => transientClips;
        public AudioClip[] BodyClips => bodyClips;
        public AudioClip[] TailClips => tailClips;
        public bool AutoReloadOnEmpty => autoReloadOnEmpty;
        public bool ReloadCancelable => reloadCancelable;

        public WeaponCatalogEntry ToCatalogEntry() => new WeaponCatalogEntry
        {
            weaponId = weaponId,
            displayName = displayName,
            damage = damage,
            fireRateMs = fireRateMs,
            magSize = magSize,
            reloadMs = reloadMs,
            unlockLevel = unlockLevel
        };

        public void ConfigureForTesting(
            string id, string name, int dmg, int rateMs, int mag, int relMs, FireMode mode,
            bool autoReload = true, bool cancelable = false,
            float sBase = 0.5f, float sPerShot = 1.0f, float sRecov = 4.0f, float sMax = 4.0f)
        {
            weaponId = id;
            displayName = name;
            damage = dmg;
            fireRateMs = rateMs;
            magSize = mag;
            reloadMs = relMs;
            fireMode = mode;
            autoReloadOnEmpty = autoReload;
            reloadCancelable = cancelable;
            spreadBaseDeg = sBase;
            spreadPerShotDeg = sPerShot;
            spreadRecoveryDegPerSec = sRecov;
            spreadMaxDeg = sMax;
            OnValidate();
        }

        private void OnValidate()
        {
            if (string.IsNullOrWhiteSpace(weaponId)) weaponId = "unnamed";
            if (weaponId.Length > 32)
            {
                Debug.LogWarning($"WeaponId '{weaponId}' exceeds 32 chars; truncating.");
                weaponId = weaponId.Substring(0, 32);
            }
            if (damage < 1) damage = 1;
            if (fireRateMs < 30)
            {
                Debug.LogWarning($"Weapon '{weaponId}' fireRateMs < 30 clamped to 30.");
                fireRateMs = 30;
            }
            if (magSize < 1) magSize = 1;
            if (reloadMs < 100) reloadMs = 100;
            if (unlockLevel < 1) unlockLevel = 1;
            spreadBaseDeg = Mathf.Max(0f, spreadBaseDeg);
            spreadPerShotDeg = Mathf.Max(0f, spreadPerShotDeg);
            spreadRecoveryDegPerSec = Mathf.Max(0f, spreadRecoveryDegPerSec);
            spreadMaxDeg = Mathf.Max(spreadBaseDeg, spreadMaxDeg);
            boltSpeedMps = Mathf.Max(5f, boltSpeedMps);
            boltMaxRangeM = Mathf.Max(2f, boltMaxRangeM);
        }
    }
}
