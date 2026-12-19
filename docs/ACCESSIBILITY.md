# Light Wars AR — Accessibility

Implemented across `SettingsService`, `DesignTokens`, `HudLayoutConfig`, and `IHapticsService`:
- **Colour-Blind & High-Contrast Support**: `ColourAssistMode` (`Default`, `Deuteranopia`, `Protanopia`, `Tritanopia`, `HighContrast`) + non-colour shape/text badges (`[▲ ALPHA]` / `[◆ OMEGA]`) so critical cues never rely on colour alone.
- **Text & Layout Scaling**: `TextScale` (`0.85x–1.40x`) and `ButtonScale` (`0.90x–1.30x`).
- **Control Layout**: `LeftHandedLayout` mirrors HUD controls via `HudLayoutConfig.LeftHandedMirror`.
- **Audio & Haptics**: Independent `Master`, `Music`, `Sfx`, `Ui` volumes, `VisualAudioCues` toggle, and `HapticsEnabled` toggle.
- *Evaluation Note*: Formal WCAG / platform accessibility audit on physical Android TalkBack & iOS VoiceOver devices is pending manual testing.
