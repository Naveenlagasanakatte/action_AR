namespace LightWars.Core
{
    public readonly struct NavigationChangedEvent
    {
        public readonly ScreenId Previous;
        public readonly ScreenId Current;

        public NavigationChangedEvent(ScreenId previous, ScreenId current)
        {
            Previous = previous;
            Current = current;
        }
    }

    public readonly struct SettingsChangedEvent
    {
        public readonly SettingsData Settings;
        public SettingsChangedEvent(in SettingsData settings) { Settings = settings; }
    }

    public readonly struct SafetyGuardStateChangedEvent
    {
        public readonly bool IsGameplayBlocked;
        public readonly SafetyBlockReason Reason;
        public readonly string MessageKey;

        public SafetyGuardStateChangedEvent(bool isGameplayBlocked, SafetyBlockReason reason, string messageKey)
        {
            IsGameplayBlocked = isGameplayBlocked;
            Reason = reason;
            MessageKey = messageKey;
        }
    }

    public readonly struct OnboardingStageChangedEvent
    {
        public readonly OnboardingStage Stage;
        public readonly bool Completed;

        public OnboardingStageChangedEvent(OnboardingStage stage, bool completed)
        {
            Stage = stage;
            Completed = completed;
        }
    }

    public readonly struct LocaleChangedEvent
    {
        public readonly string LocaleCode;
        public LocaleChangedEvent(string localeCode) { LocaleCode = localeCode; }
    }

    public readonly struct ToastMessageEvent
    {
        public readonly string Message;
        public readonly bool IsError;

        public ToastMessageEvent(string message, bool isError = false)
        {
            Message = message;
            IsError = isError;
        }
    }
}
