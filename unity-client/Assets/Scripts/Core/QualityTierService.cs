namespace LightWars.Core
{
    public enum QualityTier
    {
        High = 0,
        Med = 1,
        Low = 2
    }

    public readonly struct TierChangedEvent
    {
        public readonly QualityTier Tier;
        public TierChangedEvent(QualityTier tier) { Tier = tier; }
    }

    /// <summary>
    /// Exposes current QualityTier (High/Med/Low) and emits TierChangedEvent.
    /// Phase 6 QualityGovernor drives transitions automatically on thermal warnings.
    /// </summary>
    public sealed class QualityTierService
    {
        private readonly EventBus _eventBus;
        public QualityTier CurrentTier { get; private set; }

        public QualityTierService(EventBus eventBus, QualityTier initialTier = QualityTier.High)
        {
            _eventBus = eventBus;
            CurrentTier = initialTier;
        }

        public void SetTier(QualityTier nextTier)
        {
            if (CurrentTier == nextTier) return;
            CurrentTier = nextTier;
            _eventBus?.Publish(new TierChangedEvent(nextTier));
        }
    }
}
