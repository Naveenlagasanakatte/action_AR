# Light Wars AR — UI Architecture

- **Framework**: Unity uGUI + `Unity.InputSystem`, isolated in `LightWars.UI` (references only `LightWars.Core` and `Unity.InputSystem`).
- **Navigation (`NavigationService`)**: Stack-based router managing `ScreenId` (`Splash`, `Onboarding`, `HomeHub`, `ModeSelection`, `Lobby`, `Loadout`, `Inventory`, `Leaderboard`, `Profile`, `Shop`, `Settings`, `Privacy`, `SafetyGate`, `Calibration`, `InGameHud`, `Pause`, `PostMatch`). Prevents duplicate pushes and blocks `InGameHud` entry until `SafetyGate` is acknowledged.
- **Scene Generation**: `LightWars > Create Main UX Scene` ([MainUxSceneCreator.cs](file:///d:/my%20code/mygame/unity-client/Assets/Scripts/UI/Editor/MainUxSceneCreator.cs)) generates `Assets/Scenes/MainUX.unity` with `LwSafeAreaFitter`.
