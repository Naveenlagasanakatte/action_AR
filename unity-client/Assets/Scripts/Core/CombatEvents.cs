using UnityEngine;

namespace LightWars.Core
{
    public readonly struct ShotFiredEvent
    {
        public readonly string WeaponId;
        public readonly Pose MuzzlePose;
        public readonly Ray AimRay;
        public readonly int FrameIndex;
        public readonly double TimestampSec;

        public ShotFiredEvent(string weaponId, Pose muzzlePose, Ray aimRay, int frameIndex, double timestampSec)
        {
            WeaponId = weaponId;
            MuzzlePose = muzzlePose;
            AimRay = aimRay;
            FrameIndex = frameIndex;
            TimestampSec = timestampSec;
        }
    }

    public readonly struct DryFireEvent
    {
        public readonly string WeaponId;
        public DryFireEvent(string weaponId) { WeaponId = weaponId; }
    }

    public readonly struct ReloadStartedEvent
    {
        public readonly string WeaponId;
        public readonly float DurationSeconds;
        public ReloadStartedEvent(string weaponId, float durationSeconds)
        {
            WeaponId = weaponId;
            DurationSeconds = durationSeconds;
        }
    }

    public readonly struct ReloadFinishedEvent
    {
        public readonly string WeaponId;
        public readonly int NewAmmo;
        public ReloadFinishedEvent(string weaponId, int newAmmo)
        {
            WeaponId = weaponId;
            NewAmmo = newAmmo;
        }
    }

    public readonly struct AmmoChangedEvent
    {
        public readonly string WeaponId;
        public readonly int CurrentAmmo;
        public readonly int MagSize;
        public AmmoChangedEvent(string weaponId, int currentAmmo, int magSize)
        {
            WeaponId = weaponId;
            CurrentAmmo = currentAmmo;
            MagSize = magSize;
        }
    }

    public readonly struct SpreadChangedEvent
    {
        public readonly float SpreadDegrees;
        public SpreadChangedEvent(float spreadDegrees) { SpreadDegrees = spreadDegrees; }
    }

    public readonly struct WeaponEquippedEvent
    {
        public readonly string WeaponId;
        public readonly string DisplayName;
        public WeaponEquippedEvent(string weaponId, string displayName)
        {
            WeaponId = weaponId;
            DisplayName = displayName;
        }
    }

    public readonly struct HitConfirmedEvent
    {
        public readonly bool IsHeadshot;
        public HitConfirmedEvent(bool isHeadshot) { IsHeadshot = isHeadshot; }
    }

    public readonly struct GrenadeRequestedEvent { }
    public readonly struct PowerUpRequestedEvent { }
    public readonly struct ReloadRequestedEvent { }

    public readonly struct FireInputEvent
    {
        public readonly bool Held;
        public FireInputEvent(bool held) { Held = held; }
    }

    public readonly struct MatchLockChangedEvent
    {
        public readonly bool IsLocked;
        public MatchLockChangedEvent(bool isLocked) { IsLocked = isLocked; }
    }
}
