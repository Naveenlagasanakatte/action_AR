namespace LightWars.Core
{
    public readonly struct QualityLevelChangedEvent
    {
        public readonly int FromLevel;
        public readonly int ToLevel;
        public readonly string Reason;
        public readonly ThermalLevel Thermal;
        public readonly float FrameP95Ms;

        public QualityLevelChangedEvent(int from, int to, string reason, ThermalLevel thermal, float frameP95Ms)
        {
            FromLevel = from;
            ToLevel = to;
            Reason = reason;
            Thermal = thermal;
            FrameP95Ms = frameP95Ms;
        }
    }

    public readonly struct ThermalWarningEvent
    {
        public readonly ThermalLevel Thermal;
        public ThermalWarningEvent(ThermalLevel thermal) { Thermal = thermal; }
    }

    public readonly struct HeatCriticalEvent
    {
        public readonly bool ShouldPauseSolo;
        public HeatCriticalEvent(bool shouldPauseSolo) { ShouldPauseSolo = shouldPauseSolo; }
    }

    public readonly struct BatterySaverChangedEvent
    {
        public readonly bool Enabled;
        public readonly bool IsAutoSuggestion;
        public BatterySaverChangedEvent(bool enabled, bool isAutoSuggestion)
        {
            Enabled = enabled;
            IsAutoSuggestion = isAutoSuggestion;
        }
    }
}
