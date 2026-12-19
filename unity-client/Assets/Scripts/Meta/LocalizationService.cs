using System;
using System.Collections.Generic;
using System.Globalization;
using LightWars.Core;

namespace LightWars.Meta
{
    /// <summary>
    /// English-first centralized localization service with fallback, pluralization,
    /// and culture-aware number/date formatting.
    /// </summary>
    public sealed class LocalizationService : ILocalizationService
    {
        private readonly EventBus _bus;
        private readonly Dictionary<string, Dictionary<string, string>> _tables =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        public string CurrentLocale { get; private set; } = "en";

        public LocalizationService(EventBus bus = null)
        {
            _bus = bus;
            RegisterEnglishDefaults();
        }

        public void SetLocale(string localeCode)
        {
            string normalized = string.IsNullOrWhiteSpace(localeCode) ? "en" : localeCode.Trim().ToLowerInvariant();
            if (!_tables.ContainsKey(normalized))
            {
                normalized = "en";
            }
            CurrentLocale = normalized;
            _bus?.Publish(new LocaleChangedEvent(CurrentLocale));
        }

        public string Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            if (_tables.TryGetValue(CurrentLocale, out var active) && active.TryGetValue(key, out string val))
                return val;
            if (_tables.TryGetValue("en", out var en) && en.TryGetValue(key, out string enVal))
                return enVal;
            return key;
        }

        public string FormatPlural(string singularKey, string pluralKey, int count)
        {
            string template = count == 1 ? Get(singularKey) : Get(pluralKey);
            return string.Format(CultureInfo.InvariantCulture, template, count);
        }

        public string FormatNumber(int value) => value.ToString("N0", GetCulture());

        private CultureInfo GetCulture()
        {
            try { return CultureInfo.GetCultureInfo(CurrentLocale); }
            catch { return CultureInfo.InvariantCulture; }
        }

        private void RegisterEnglishDefaults()
        {
            _tables["en"] = new Dictionary<string, string>
            {
                { "app.title", "LIGHT WARS AR" },
                { "splash.loading", "Initializing systems..." },
                { "splash.retry", "Retry Connection" },
                { "home.solo", "SOLO WAVES" },
                { "home.ffa", "FREE-FOR-ALL (2-4)" },
                { "home.teams", "TEAMS (3v3)" },
                { "safety.title", "SAFETY CHECK BEFORE PLAY" },
                { "safety.body", "Stay in a clear indoor/outdoor area away from roads, stairs, balconies, and fragile objects. Do not run while looking at your phone, and never play while driving or cycling. Stop immediately if visibility or tracking becomes unreliable." },
                { "safety.ack", "I Understand & Will Play Safely" },
                { "guard.tracking_lost", "AR Tracking Lost — Point phone at a well-lit textured surface." },
                { "guard.low_light", "Low Light Detected — Move to a brighter area for reliable vision." },
                { "guard.camera_denied", "Camera Permission Required — Enable Camera in Device Settings." },
                { "guard.camera_interrupted", "Camera Interrupted — Tap Resume after returning to the app." },
                { "guard.thermal_critical", "Device Overheating — Gameplay paused to cool down." },
                { "guard.app_backgrounded", "Session Paused — Recheck surroundings and tap Resume." },
                { "privacy.title", "PRIVACY & ON-DEVICE CAMERA" },
                { "privacy.camera_detail", "Camera frames (320x320 / 416x416) are processed strictly on your device for person detection. Raw camera images are never uploaded to any server." },
                { "player.singular", "{0} Player" },
                { "player.plural", "{0} Players" }
            };
        }
    }
}
