using System;

namespace LightWars.Core
{
    public enum ScreenId : byte
    {
        Splash = 0,
        Onboarding = 1,
        HomeHub = 2,
        ModeSelection = 3,
        Lobby = 4,
        Loadout = 5,
        Inventory = 6,
        Leaderboard = 7,
        Profile = 8,
        Shop = 9,
        Settings = 10,
        Privacy = 11,
        SafetyGate = 12,
        Calibration = 13,
        InGameHud = 14,
        Pause = 15,
        PostMatch = 16
    }

    public enum OnboardingStage : byte
    {
        Welcome = 0,
        Permissions = 1,
        ARInitialization = 2,
        SafePlayArea = 3,
        Controls = 4,
        SoloTutorial = 5,
        MultiplayerOverview = 6,
        Completion = 7
    }

    public enum ColourAssistMode : byte
    {
        Default = 0,
        Deuteranopia = 1,
        Protanopia = 2,
        Tritanopia = 3,
        HighContrast = 4
    }

    public enum SafetyBlockReason : byte
    {
        None = 0,
        SafetyGateUnacknowledged = 1,
        TrackingLost = 2,
        LowLight = 3,
        CameraPermissionDenied = 4,
        CameraInterrupted = 5,
        ThermalCritical = 6,
        AppBackgrounded = 7
    }

    [Serializable]
    public struct SettingsData
    {
        public int QualityPreset;        // 0=High, 1=Med, 2=Low
        public int TargetFrameRate;      // 30 or 60
        public bool BatterySaver;
        public bool ArDiagnostics;
        public float MasterVolume;       // 0..1
        public float MusicVolume;        // 0..1
        public float SfxVolume;          // 0..1
        public float UiVolume;           // 0..1
        public bool LeftHandedLayout;
        public float ButtonScale;        // 0.9..1.3
        public float AimSensitivity;     // 0.5..2.0
        public bool HapticsEnabled;
        public float TextScale;          // 0.85..1.40
        public bool HighContrast;
        public ColourAssistMode ColourAssist;
        public bool VisualAudioCues;
        public string LocaleCode;        // "en"

        public static SettingsData CreateDefault() => new SettingsData
        {
            QualityPreset = 0,
            TargetFrameRate = 60,
            BatterySaver = false,
            ArDiagnostics = false,
            MasterVolume = 1.0f,
            MusicVolume = 0.7f,
            SfxVolume = 1.0f,
            UiVolume = 0.8f,
            LeftHandedLayout = false,
            ButtonScale = 1.0f,
            AimSensitivity = 1.0f,
            HapticsEnabled = true,
            TextScale = 1.0f,
            HighContrast = false,
            ColourAssist = ColourAssistMode.Default,
            VisualAudioCues = true,
            LocaleCode = "en"
        };
    }

    public interface ISettingsStorage
    {
        void SaveString(string key, string value);
        string LoadString(string key, string defaultValue);
        void SaveInt(string key, int value);
        int LoadInt(string key, int defaultValue);
    }

    public interface INavigationService
    {
        ScreenId CurrentScreen { get; }
        bool IsSafetyAcknowledged { get; }
        void AcknowledgeSafetyGate();
        void ResetSafetyGate();
        bool NavigateTo(ScreenId target);
        bool GoBack();
        void ClearTo(ScreenId root);
    }

    public interface ISettingsService
    {
        SettingsData Current { get; }
        void Update(in SettingsData next);
        void ResetToDefaults();
    }

    public interface ILocalizationService
    {
        string CurrentLocale { get; }
        void SetLocale(string localeCode);
        string Get(string key);
        string FormatPlural(string singularKey, string pluralKey, int count);
    }
}
