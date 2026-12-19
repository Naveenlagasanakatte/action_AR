namespace LightWars.Core
{
    public readonly struct ProfileUpdatedEvent
    {
        public readonly PlayerProfileData Profile;
        public ProfileUpdatedEvent(in PlayerProfileData profile) { Profile = profile; }
    }

    public readonly struct LevelUpEvent
    {
        public readonly int PreviousLevel;
        public readonly int NewLevel;
        public LevelUpEvent(int previousLevel, int newLevel)
        {
            PreviousLevel = previousLevel;
            NewLevel = newLevel;
        }
    }

    public readonly struct LoadoutSavedEvent
    {
        public readonly LoadoutSlotData Loadout;
        public readonly bool Success;
        public readonly string ErrorMessage;

        public LoadoutSavedEvent(in LoadoutSlotData loadout, bool success, string errorMessage = null)
        {
            Loadout = loadout;
            Success = success;
            ErrorMessage = errorMessage;
        }
    }

    public readonly struct TacticalActivatedEvent
    {
        public readonly byte CasterSlot;
        public readonly TacticalItemType Item;
        public readonly TacticalUseResult Result;
        public readonly float CooldownSeconds;
        public readonly ushort Magnitude;

        public TacticalActivatedEvent(byte casterSlot, TacticalItemType item, TacticalUseResult result, float cooldownSeconds, ushort magnitude)
        {
            CasterSlot = casterSlot;
            Item = item;
            Result = result;
            CooldownSeconds = cooldownSeconds;
            Magnitude = magnitude;
        }
    }

    public readonly struct LeaderboardUpdatedEvent
    {
        public readonly string BoardType;
        public readonly LeaderboardEntryData[] Entries;
        public LeaderboardUpdatedEvent(string boardType, LeaderboardEntryData[] entries)
        {
            BoardType = boardType;
            Entries = entries;
        }
    }

    public readonly struct PurchaseStateChangedEvent
    {
        public readonly string ProductId;
        public readonly PurchaseLifecycleState State;
        public readonly string Message;

        public PurchaseStateChangedEvent(string productId, PurchaseLifecycleState state, string message)
        {
            ProductId = productId;
            State = state;
            Message = message;
        }
    }

    public readonly struct PostMatchSummaryReadyEvent
    {
        public readonly PostMatchSummaryData Summary;
        public PostMatchSummaryReadyEvent(in PostMatchSummaryData summary) { Summary = summary; }
    }
}
