using System;
using System.Collections.Generic;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Meta
{
    public sealed class InMemorySettingsStorage : ISettingsStorage
    {
        private readonly Dictionary<string, string> _strings = new Dictionary<string, string>();
        private readonly Dictionary<string, int> _ints = new Dictionary<string, int>();

        public void SaveString(string key, string value) => _strings[key] = value;
        public string LoadString(string key, string defaultValue) => _strings.TryGetValue(key, out var v) ? v : defaultValue;
        public void SaveInt(string key, int value) => _ints[key] = value;
        public int LoadInt(string key, int defaultValue) => _ints.TryGetValue(key, out var v) ? v : defaultValue;
    }

    public sealed class PlayerPrefsSettingsStorage : ISettingsStorage
    {
        public void SaveString(string key, string value) { PlayerPrefs.SetString(key, value ?? string.Empty); PlayerPrefs.Save(); }
        public string LoadString(string key, string defaultValue) => PlayerPrefs.GetString(key, defaultValue);
        public void SaveInt(string key, int value) { PlayerPrefs.SetInt(key, value); PlayerPrefs.Save(); }
        public int LoadInt(string key, int defaultValue) => PlayerPrefs.GetInt(key, defaultValue);
    }

    /// <summary>
    /// Validates, clamps, and persists local device & accessibility settings.
    /// Applies haptics and audio/quality hooks immediately on update.
    /// </summary>
    public sealed class SettingsService : ISettingsService
    {
        private const string StorageKey = "lw.settings.json";
        private readonly ISettingsStorage _storage;
        private readonly EventBus _bus;

        public SettingsData Current { get; private set; }

        public SettingsService(ISettingsStorage storage, EventBus bus)
        {
            _storage = storage ?? throw new ArgumentNullException(nameof(storage));
            _bus = bus;
            Load();
        }

        public void Update(in SettingsData next)
        {
            SettingsData clean = Sanitize(next);
            Current = clean;
            _storage.SaveString(StorageKey, JsonUtility.ToJson(clean));
            ApplyToRuntimeSystems(clean);
            _bus?.Publish(new SettingsChangedEvent(clean));
        }

        public void ResetToDefaults()
        {
            Update(SettingsData.CreateDefault());
        }

        private void Load()
        {
            string json = _storage.LoadString(StorageKey, string.Empty);
            if (string.IsNullOrEmpty(json))
            {
                Current = SettingsData.CreateDefault();
                return;
            }
            try
            {
                Current = Sanitize(JsonUtility.FromJson<SettingsData>(json));
            }
            catch
            {
                Current = SettingsData.CreateDefault();
            }
        }

        public static SettingsData Sanitize(in SettingsData raw)
        {
            SettingsData d = raw;
            d.QualityPreset = Mathf.Clamp(d.QualityPreset, 0, 2);
            d.TargetFrameRate = d.TargetFrameRate <= 30 ? 30 : 60;
            d.MasterVolume = Mathf.Clamp01(d.MasterVolume);
            d.MusicVolume = Mathf.Clamp01(d.MusicVolume);
            d.SfxVolume = Mathf.Clamp01(d.SfxVolume);
            d.UiVolume = Mathf.Clamp01(d.UiVolume);
            d.ButtonScale = Mathf.Clamp(d.ButtonScale, 0.90f, 1.30f);
            d.AimSensitivity = Mathf.Clamp(d.AimSensitivity, 0.50f, 2.00f);
            d.TextScale = Mathf.Clamp(d.TextScale, 0.85f, 1.40f);
            d.LocaleCode = string.IsNullOrWhiteSpace(d.LocaleCode) ? "en" : d.LocaleCode.Trim().ToLowerInvariant();
            return d;
        }

        private static void ApplyToRuntimeSystems(in SettingsData s)
        {
            if (Bootstrap.Services != null && Bootstrap.Services.TryGet<IHapticsService>(out var haptics))
            {
                haptics.Enabled = s.HapticsEnabled;
            }
        }
    }
}
