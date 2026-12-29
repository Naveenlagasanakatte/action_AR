using System;
using System.IO;
using LightWars.Combat.Solo;
using LightWars.Core;
using LightWars.UI;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LightWars.Combat.Editor
{
    /// <summary>
    /// Builds and validates the initial 4-scene foundation (Bootstrap -> MainMenu -> SoloArena -> Results),
    /// configures Build Settings + Android/iOS PlayerSettings, and exposes an unsigned Android dev build entrypoint.
    /// </summary>
    public static class SceneFoundationBuilder
    {
        private const string ScenesDir = "Assets/Scenes";
        private const string BootstrapPath = ScenesDir + "/" + SceneNames.Bootstrap + ".unity";
        private const string MainMenuPath = ScenesDir + "/" + SceneNames.MainMenu + ".unity";
        private const string SoloArenaPath = ScenesDir + "/" + SceneNames.SoloArena + ".unity";
        private const string ResultsPath = ScenesDir + "/" + SceneNames.Results + ".unity";

        private static readonly string[] RequiredScenePaths =
        {
            BootstrapPath,
            MainMenuPath,
            SoloArenaPath,
            ResultsPath
        };

        [MenuItem("LightWars/Build Initial 4-Scene Foundation")]
        public static void BuildInitialScenesAndConfigure()
        {
            Directory.CreateDirectory(ScenesDir);
            Font defaultFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            BuildBootstrapScene();
            BuildMainMenuScene(defaultFont);
            BuildSoloArenaScene(defaultFont);
            BuildResultsScene(defaultFont);

            ConfigureBuildSettings();
            ConfigurePlatformSettings();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[SceneFoundationBuilder] Built 4 scenes and updated Build/Player settings.");
        }

        public static void ValidateSceneFoundation()
        {
            EditorBuildSettingsScene[] buildScenes = EditorBuildSettings.scenes;
            if (buildScenes.Length != RequiredScenePaths.Length)
            {
                throw new Exception($"Expected {RequiredScenePaths.Length} build scenes, found {buildScenes.Length}.");
            }

            for (int i = 0; i < RequiredScenePaths.Length; i++)
            {
                string expected = RequiredScenePaths[i];
                if (!File.Exists(expected))
                {
                    throw new Exception($"Missing scene file: {expected}");
                }
                if (buildScenes[i].path != expected || !buildScenes[i].enabled)
                {
                    throw new Exception($"Build scene [{i}] mismatch: expected enabled '{expected}', got '{buildScenes[i].path}' (enabled={buildScenes[i].enabled}).");
                }
            }

            ValidateScene("Bootstrap", BootstrapPath,
                go => go.GetComponent<Bootstrap>() != null,
                go => go.GetComponent<BootstrapSceneLoader>() != null);
            ValidateScene("MainMenu", MainMenuPath,
                go => go.GetComponent<MainMenuController>() != null,
                go => go.GetComponent<Canvas>() != null,
                go => go.GetComponent<EventSystem>() != null);
            ValidateScene("SoloArena", SoloArenaPath,
                go => go.GetComponent<SoloArenaController>() != null,
                go => go.GetComponent<BoltSystem>() != null,
                go => go.GetComponent<HudController>() != null,
                go => go.GetComponent<SoloRunUI>() != null,
                go => go.GetComponent<DesktopMouseLookController>() != null,
                go => go.GetComponent<HoldToFireButton>() != null,
                go => go.GetComponent<EventSystem>() != null);
            ValidateScene("Results", ResultsPath,
                go => go.GetComponent<ResultsScreenController>() != null,
                go => go.GetComponent<Canvas>() != null,
                go => go.GetComponent<EventSystem>() != null);

            Debug.Log("[SceneFoundationBuilder] VALIDATION PASSED: 4 scenes exist, match Build Settings, 0 missing scripts.");
        }

        public static void BuildAndroidDevApk()
        {
            string outDir = "Builds/Android";
            string outPath = Path.Combine(outDir, "LightWarsAR-dev.apk");
            Directory.CreateDirectory(outDir);

            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

            var options = new BuildPlayerOptions
            {
                scenes = RequiredScenePaths,
                locationPathName = outPath,
                target = BuildTarget.Android,
                options = BuildOptions.Development
            };

            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[SceneFoundationBuilder] Android Dev Build -> {outPath} | Result={report.summary.result} | Size={report.summary.totalSize} bytes | Errors={report.summary.totalErrors} | Warnings={report.summary.totalWarnings}");
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                throw new Exception($"Android dev build failed: {report.summary.result}");
            }
        }

        private static void BuildBootstrapScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var bootstrapGo = new GameObject("Bootstrap");
            bootstrapGo.AddComponent<Bootstrap>();
            bootstrapGo.AddComponent<BootstrapSceneLoader>();

            EditorSceneManager.SaveScene(scene, BootstrapPath);
        }

        private static void BuildMainMenuScene(Font font)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            CreateInputSystemEventSystem();

            GameObject safeRoot = CreateOverlayCanvas("MainMenuCanvas");
            var menuCtrl = safeRoot.AddComponent<MainMenuController>();

            CreateText(safeRoot.transform, "TitleText", font, "LIGHT WARS AR", 64,
                new Vector2(0.5f, 0.72f), new Vector2(900f, 120f), TextAnchor.MiddleCenter);
            Text status = CreateText(safeRoot.transform, "StatusText", font, "Placeholder Menu — Solo Mode Ready", 30,
                new Vector2(0.5f, 0.62f), new Vector2(900f, 80f), TextAnchor.MiddleCenter);

            Button playBtn = CreateButton(safeRoot.transform, "PlaySoloButton", font, "PLAY SOLO",
                new Vector2(0.5f, 0.44f), new Vector2(460f, 110f));
            UnityEventTools.AddPersistentListener(playBtn.onClick, menuCtrl.OnClickPlaySolo);

            AssignField(menuCtrl, "statusText", status);
            EditorSceneManager.SaveScene(scene, MainMenuPath);
        }

        private static void BuildSoloArenaScene(Font font)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            CreateInputSystemEventSystem();

            // Placeholder ground plane so spatial orientation is legible in Editor without AR hardware.
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground_Placeholder_TODO";
            ground.transform.position = Vector3.zero;
            ground.transform.localScale = new Vector3(2f, 1f, 2f);

            var systems = new GameObject("SoloSystems");
            var boltSys = systems.AddComponent<BoltSystem>();
            var impactPool = systems.AddComponent<ImpactDecalAndExplosionPool>();
            systems.AddComponent<DroneAudioPool>();
            systems.AddComponent<WeaponAudioPlayer>();

            var arenaRoot = new GameObject("ArenaRoot");
            var arenaCtrl = systems.AddComponent<SoloArenaController>();

            GameObject safeRoot = CreateOverlayCanvas("SoloHUDCanvas");
            var hud = safeRoot.AddComponent<HudController>();
            safeRoot.AddComponent<DamageFeedbackUI>();
            var soloUi = safeRoot.AddComponent<SoloRunUI>();

            Text status = CreateText(safeRoot.transform, "ArenaStatusText", font, "AR: Placeholder (No Device)", 24,
                new Vector2(0.5f, 0.94f), new Vector2(960f, 52f), TextAnchor.MiddleCenter);
            Text waveText = CreateText(safeRoot.transform, "WaveText", font, "WAVE 0", 34,
                new Vector2(0.18f, 0.88f), new Vector2(300f, 56f), TextAnchor.MiddleLeft);
            Text enemyCountText = CreateText(safeRoot.transform, "EnemyCountText", font, "ENEMIES 0", 30,
                new Vector2(0.50f, 0.88f), new Vector2(300f, 56f), TextAnchor.MiddleCenter);
            Text scoreText = CreateText(safeRoot.transform, "ScoreText", font, "SCORE 0", 30,
                new Vector2(0.82f, 0.88f), new Vector2(300f, 56f), TextAnchor.MiddleRight);
            Text accuracyText = CreateText(safeRoot.transform, "AccuracyText", font, "ACC 0%", 26,
                new Vector2(0.82f, 0.83f), new Vector2(260f, 44f), TextAnchor.MiddleRight);
            Text healthText = CreateText(safeRoot.transform, "HealthText", font, "HP 100/100  SHD 50/50", 32,
                new Vector2(0.28f, 0.22f), new Vector2(520f, 56f), TextAnchor.MiddleLeft);
            Text weaponText = CreateText(safeRoot.transform, "WeaponText", font, "Pulse Pistol", 28,
                new Vector2(0.75f, 0.28f), new Vector2(360f, 48f), TextAnchor.MiddleCenter);
            Text ammoText = CreateText(safeRoot.transform, "AmmoText", font, "12/12", 42,
                new Vector2(0.75f, 0.22f), new Vector2(360f, 64f), TextAnchor.MiddleCenter);

            var safetyGo = new GameObject("SafetyBanner", typeof(RectTransform), typeof(Image));
            safetyGo.transform.SetParent(safeRoot.transform, false);
            var sRt = safetyGo.GetComponent<RectTransform>();
            sRt.anchorMin = sRt.anchorMax = new Vector2(0.5f, 0.72f);
            sRt.sizeDelta = new Vector2(900f, 90f);
            safetyGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);
            Text safetyText = CreateText(safetyGo.transform, "SafetyBannerText", font,
                "Look around: stairs, traffic, fragile objects", 26,
                new Vector2(0.5f, 0.5f), new Vector2(860f, 80f), TextAnchor.MiddleCenter);
            safetyGo.SetActive(false);

            Button fireBtn = CreateButton(safeRoot.transform, "FireButton", font, "FIRE",
                new Vector2(0.75f, 0.11f), new Vector2(280f, 110f));
            var holdFire = fireBtn.gameObject.AddComponent<HoldToFireButton>();
            AssignField(holdFire, "hud", hud);

            Button reloadBtn = CreateButton(safeRoot.transform, "ReloadButton", font, "RELOAD",
                new Vector2(0.25f, 0.11f), new Vector2(260f, 100f));
            Button endBtn = CreateButton(safeRoot.transform, "EndRunButton", font, "END RUN",
                new Vector2(0.84f, 0.94f), new Vector2(200f, 64f));

            UnityEventTools.AddPersistentListener(reloadBtn.onClick, hud.OnReloadPressed);
            UnityEventTools.AddPersistentListener(endBtn.onClick, arenaCtrl.OnClickEndRun);

            UnityEngine.Camera mainCam = UnityEngine.Camera.main;
            if (mainCam != null)
            {
                var mouseLook = mainCam.gameObject.AddComponent<DesktopMouseLookController>();
                AssignField(mouseLook, "targetCamera", mainCam);
            }

            AssignField(arenaCtrl, "arenaRoot", arenaRoot.transform);
            AssignField(arenaCtrl, "aimCamera", mainCam);
            AssignField(arenaCtrl, "boltSystem", boltSys);
            AssignField(arenaCtrl, "impactPool", impactPool);
            AssignField(arenaCtrl, "statusText", status);
            AssignField(arenaCtrl, "scoreText", scoreText);
            AssignField(arenaCtrl, "accuracyText", accuracyText);
            AssignField(arenaCtrl, "enemyCountText", enemyCountText);

            AssignField(hud, "ammoText", ammoText);
            AssignField(hud, "healthText", healthText);
            AssignField(hud, "weaponText", weaponText);
            AssignField(hud, "waveText", waveText);

            AssignField(soloUi, "safetyBannerRoot", safetyGo);
            AssignField(soloUi, "safetyBannerText", safetyText);

            EditorSceneManager.SaveScene(scene, SoloArenaPath);
        }

        private static void BuildResultsScene(Font font)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            CreateInputSystemEventSystem();

            GameObject safeRoot = CreateOverlayCanvas("ResultsCanvas");
            var resultsCtrl = safeRoot.AddComponent<ResultsScreenController>();

            Text title = CreateText(safeRoot.transform, "TitleText", font, "MATCH RESULTS", 56,
                new Vector2(0.5f, 0.72f), new Vector2(900f, 100f), TextAnchor.MiddleCenter);
            Text summary = CreateText(safeRoot.transform, "SummaryText", font, "No match result recorded yet.", 36,
                new Vector2(0.5f, 0.56f), new Vector2(900f, 220f), TextAnchor.MiddleCenter);

            Button playAgainBtn = CreateButton(safeRoot.transform, "PlayAgainButton", font, "PLAY AGAIN",
                new Vector2(0.5f, 0.36f), new Vector2(440f, 100f));
            Button menuBtn = CreateButton(safeRoot.transform, "MainMenuButton", font, "MAIN MENU",
                new Vector2(0.5f, 0.24f), new Vector2(440f, 100f));

            UnityEventTools.AddPersistentListener(playAgainBtn.onClick, resultsCtrl.OnClickPlayAgain);
            UnityEventTools.AddPersistentListener(menuBtn.onClick, resultsCtrl.OnClickMainMenu);

            AssignField(resultsCtrl, "titleText", title);
            AssignField(resultsCtrl, "summaryText", summary);
            EditorSceneManager.SaveScene(scene, ResultsPath);
        }

        private static void ConfigureBuildSettings()
        {
            var scenes = new EditorBuildSettingsScene[RequiredScenePaths.Length];
            for (int i = 0; i < RequiredScenePaths.Length; i++)
            {
                scenes[i] = new EditorBuildSettingsScene(RequiredScenePaths[i], true);
            }
            EditorBuildSettings.scenes = scenes;
        }

        private static void ConfigurePlatformSettings()
        {
            PlayerSettings.companyName = "LightWars";
            PlayerSettings.productName = "Light Wars AR";
            PlayerSettings.bundleVersion = "0.1.0";

            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.lightwars.ar");
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24; // Required by ARCore 6.0
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;

            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS, "com.lightwars.ar");
            PlayerSettings.iOS.targetOSVersionString = "15.0";

            // Ensure the New Input System is enabled for InputSystemUIInputModule & HudController Keyboard.current.
            UnityEngine.Object[] psAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (psAssets != null && psAssets.Length > 0)
            {
                var so = new SerializedObject(psAssets[0]);
                SerializedProperty inputProp = so.FindProperty("activeInputHandler");
                if (inputProp != null)
                {
                    inputProp.intValue = 1; // Input System Package (New)
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        private static void ValidateScene(string label, string path, params Func<GameObject, bool>[] requiredPredicates)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            GameObject[] roots = scene.GetRootGameObjects();
            var matched = new bool[requiredPredicates.Length];
            int missingScripts = 0;

            foreach (GameObject root in roots)
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    GameObject go = t.gameObject;
                    missingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
                    for (int i = 0; i < requiredPredicates.Length; i++)
                    {
                        if (!matched[i] && requiredPredicates[i](go)) matched[i] = true;
                    }
                }
            }

            if (missingScripts > 0)
            {
                throw new Exception($"Scene '{label}' has {missingScripts} missing script component(s).");
            }
            for (int i = 0; i < matched.Length; i++)
            {
                if (!matched[i])
                {
                    throw new Exception($"Scene '{label}' is missing required component predicate [{i}].");
                }
            }
            Debug.Log($"[SceneFoundationBuilder] Scene OK: {label} ({roots.Length} roots, 0 missing scripts).");
        }

        private static void CreateInputSystemEventSystem()
        {
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        private static GameObject CreateOverlayCanvas(string name)
        {
            var canvasGo = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);

            var safeArea = new GameObject("SafeAreaRoot", typeof(RectTransform), typeof(LwSafeAreaFitter));
            safeArea.transform.SetParent(canvasGo.transform, false);
            var rt = safeArea.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return safeArea;
        }

        private static Text CreateText(Transform parent, string name, Font font, string content, int fontSize,
            Vector2 anchor, Vector2 size, TextAnchor align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.sizeDelta = size;
            var txt = go.GetComponent<Text>();
            txt.font = font;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.alignment = align;
            txt.color = Color.white;
            return txt;
        }

        private static Button CreateButton(Transform parent, string name, Font font, string label,
            Vector2 anchor, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.sizeDelta = size;
            go.GetComponent<Image>().color = new Color(0.10f, 0.45f, 0.65f, 0.95f);
            var btn = go.GetComponent<Button>();

            CreateText(go.transform, "Label", font, label, 34,
                new Vector2(0.5f, 0.5f), size, TextAnchor.MiddleCenter);
            return btn;
        }

        private static void AssignField(UnityEngine.Object target, string fieldName, UnityEngine.Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}
