# Light Wars AR — Known Limitations

1. **Unity Editor & Device Runs**: Unity 6 (`6000.0.32f1`) is not installed in the development CLI; C# compilation, scene generation (`MainUxSceneCreator`), and EditMode/PlayMode test execution must be verified in Unity 6 / CI.
2. **Cross-Device AR Alignment**: Uses `HostOriginFallbackProvider` in development until an `ICloudAnchorBackend` (ARCore Cloud Anchors / ARKit WorldMap / QR) is provisioned with credentials.
3. **In-App Purchases**: Backend Apple/Google verifiers are stubs pending live store credentials; `com.unity.purchasing` must be added to `unity-client/Packages/manifest.json` before store builds.
4. **Usability & Accessibility Evaluation**: 5-player usability test and TalkBack/VoiceOver audits require physical Android & iOS devices.
5. **UDP Transport Confidentiality (`v1`)**: Phase 8 `v1` UDP uses `sessionId` + IP binding without DTLS/QUIC encryption (documented in [SECURITY_AUDIT.md](file:///d:/my%20code/mygame/docs/SECURITY_AUDIT.md)).
