using System;

namespace LightWars.Core
{
    public enum TacticalItemType : byte
    {
        EmpGrenade = 0,
        Rocket = 1,
        ShieldBoost = 2
    }

    public enum TacticalUseResult : byte
    {
        Activated = 0,
        Cooldown = 1,
        NoCharge = 2,
        Invalid = 3
    }

    public enum PurchaseLifecycleState : byte
    {
        Created = 0,
        Pending = 1,
        Verification = 2,
        Granted = 3,
        Cancelled = 4,
        Failed = 5,
        Rejected = 6,
        Refunded = 7,
        Revoked = 8
    }

    [Serializable]
    public struct PlayerProfileData
    {
        public string UserId;
        public string Username;
        public int Level;
        public int Xp;
        public int XpIntoLevel;
        public int XpForNext;
        public int Coins;
        public int ActiveLoadoutSlot;
        public int PendingRewardsCount;
        public string[] UnlockedWeapons;
        public string[] UnlockedTacticals;
        public string[] UnlockedSkins;
        public string CreatedAtIso;
    }

    [Serializable]
    public struct LoadoutSlotData
    {
        public int SlotIndex;
        public string WeaponId;
        public string TacticalItem;
        public string SkinId;
    }

    [Serializable]
    public struct LeaderboardEntryData
    {
        public int Rank;
        public string UserId;
        public string DisplayName;
        public int Score;
    }

    [Serializable]
    public struct IapProductData
    {
        public string ProductId;
        public string DisplayName;
        public string Description;
        public int PriceUsdCents;
        public string[] GrantedSkinIds;
        public bool IsCosmeticOnly;
    }

    [Serializable]
    public struct PostMatchSummaryData
    {
        public string Mode;
        public string WinnerNameOrTeam;
        public string MvpDisplayName;
        public int Kills;
        public int Deaths;
        public int Assists;
        public float AccuracyPct;
        public int DurationSeconds;
        public int XpEarned;
        public int CoinsEarned;
        public int NewLevel;
        public string[] NewlyUnlockedItems;
    }

    public interface IEconomyGateway
    {
        void RefreshProfile();
        void UnlockWeapon(string weaponId);
        void SaveLoadout(int slotIndex, string weaponId, string tacticalItem, string skinId);
        void ClaimReward(string rewardId);
        void FetchLeaderboard(string boardType, int limit = 20, int offset = 0);
    }

    public interface IIapService
    {
        PurchaseLifecycleState CurrentState { get; }
        void LoadProducts();
        void InitiatePurchase(string productId);
        void RestorePurchases();
    }
}
