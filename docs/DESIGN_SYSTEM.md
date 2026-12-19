# Light Wars AR — Visual Design System

Defined in [DesignTokens.cs](file:///d:/my%20code/mygame/unity-client/Assets/Scripts/UI/DesignTokens.cs):
- **Palette**: Deep Slate `#0B101B` (`SurfaceDark`), Cyan `#00E5FF` (`PrimaryCyan`), Amber `#FFB300` (`SecondaryAmber`), Safe Emerald `#00E676`, Danger Coral `#FF3D5A`.
- **Spacing & Touch Targets**: `4 / 8 / 16 / 24 dp` grid; minimum `48 dp` interactive hit targets; safe-area inset handling via `LwSafeAreaFitter`.
- **Typography**: `BaseFontSize = 18` scaled by `SettingsData.TextScale` (`0.85x–1.40x`).
- **States**: `LwToastAndModal` provides consistent loading, empty, and retryable error states without endless spinners.
