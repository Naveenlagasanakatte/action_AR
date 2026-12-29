using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    public sealed class SettingsScreen : MonoBehaviour
    {
        [SerializeField] private Toggle leftHandedToggle;
        [SerializeField] private Toggle hapticsToggle;
        [SerializeField] private Toggle highContrastToggle;
        [SerializeField] private Toggle batterySaverToggle;
        [SerializeField] private Slider textScaleSlider;
        [SerializeField] private Slider masterVolumeSlider;
        [SerializeField] private HudLayoutConfig hudLayoutConfig;
        [SerializeField] private Text versionText;

        private ISettingsService _settings;
        private INavigationService _nav;

        private void Awake()
        {
            Bootstrap.Services?.TryGet<ISettingsService>(out _settings);
            Bootstrap.Services?.TryGet<INavigationService>(out _nav);
            if (versionText != null)
            {
                versionText.text = $"Light Wars AR v{Application.version}";
            }
        }

        private void OnEnable()
        {
            if (_settings == null) return;
            SettingsData s = _settings.Current;
            if (leftHandedToggle != null) leftHandedToggle.isOn = s.LeftHandedLayout;
            if (hapticsToggle != null) hapticsToggle.isOn = s.HapticsEnabled;
            if (highContrastToggle != null) highContrastToggle.isOn = s.HighContrast;
            if (batterySaverToggle != null) batterySaverToggle.isOn = s.BatterySaver;
            if (textScaleSlider != null) textScaleSlider.value = s.TextScale;
            if (masterVolumeSlider != null) masterVolumeSlider.value = s.MasterVolume;
        }

        public void OnClickApply()
        {
            if (_settings == null) return;
            SettingsData s = _settings.Current;
            if (leftHandedToggle != null) s.LeftHandedLayout = leftHandedToggle.isOn;
            if (hapticsToggle != null) s.HapticsEnabled = hapticsToggle.isOn;
            if (highContrastToggle != null) s.HighContrast = highContrastToggle.isOn;
            if (batterySaverToggle != null) s.BatterySaver = batterySaverToggle.isOn;
            if (textScaleSlider != null) s.TextScale = textScaleSlider.value;
            if (masterVolumeSlider != null) s.MasterVolume = masterVolumeSlider.value;

            _settings.Update(s);
            if (hudLayoutConfig != null)
            {
                hudLayoutConfig.LeftHandedMirror = s.LeftHandedLayout;
            }
        }

        public void OnClickPrivacy() => _nav?.NavigateTo(ScreenId.Privacy);
        public void OnClickReplayTutorial() => _nav?.NavigateTo(ScreenId.Onboarding);
        public void OnClickBack() => _nav?.GoBack();
    }
}
