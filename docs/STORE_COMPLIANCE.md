# Light Wars AR — Store Compliance (Google Play & Apple App Store)

*Note: This document records official platform requirements checked on `2026-12-19`. Store submission requires explicit user approval and physical release builds.*

| Platform | Requirement | Official Source Checked | Date | Project Action Status |
| :--- | :--- | :--- | :--- | :--- |
| **Google Play** | New apps/updates must target **Android 16 (API 36)** or higher; existing apps target API 35+. | Google Play Target API Level Policy (`support.google.com`) | 2026-12-19 | Configure `PlayerSettings.Android.targetSdkVersion` to API 36 in Unity 6 before Play upload. |
| **Google Play** | **Data Safety** form must declare `CAMERA` access even when frames are processed strictly on-device, matching Privacy Policy URL. | Google Play Data Safety Policy (`support.google.com`) | 2026-12-19 | Declare on-device camera processing + account/purchase data; configure public Privacy Policy URL. |
| **Apple App Store** | **Guideline 5.1.1(v)**: Apps supporting account creation must offer in-app **Account Deletion** erasing user records. | Apple App Store Review Guidelines 5.1.1 (`developer.apple.com`) | 2026-12-19 | `DELETE /v1/me` implemented in FastAPI + Privacy/Settings entry point in Unity. |
| **Apple App Store** | **Guideline 5.1.1(ii)/(iv)**: Clear `NSCameraUsageDescription`; pre-permission buttons should use neutral labels ("Continue"/"Next", not "Enable"/"Allow"). | Apple App Store Review Guidelines 5.1.1 (`developer.apple.com`) | 2026-12-19 | `IosPlistPostProcessor.cs` patches `NSCameraUsageDescription`; Onboarding uses neutral "Next" flow. |
