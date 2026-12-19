# Light Wars AR — Localization Infrastructure

Implemented in [LocalizationService.cs](file:///d:/my%20code/mygame/unity-client/Assets/Scripts/Meta/LocalizationService.cs):
- English (`en`) centralized key-value string table covering splash, home, safety gate, runtime guard, and privacy strings.
- Automatic fallback to `"en"` when an unsupported locale is requested, and fallback to the key name when a key is missing.
- Culture-aware number formatting (`FormatNumber`) and pluralization (`FormatPlural`).
