using System.IO;
using LightWars.AR.Providers;
using LightWars.Core;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.ARFoundation;

namespace LightWars.Vision.Editor
{
    public sealed class DetectorTestHarnessWindow : EditorWindow
    {
        private DetectorModelConfig _modelConfig;
        private VisionSettings _settings;
        private string _imageFolder = "";

        [MenuItem("LightWars/Vision/Detector Test Harness")]
        public static void ShowWindow() => GetWindow<DetectorTestHarnessWindow>("Detector Harness");

        private void OnGUI()
        {
            GUILayout.Label("Sentis Person Detector Test Harness", EditorStyles.boldLabel);
            _modelConfig = (DetectorModelConfig)EditorGUILayout.ObjectField("Model Config", _modelConfig, typeof(DetectorModelConfig), false);
            _settings = (VisionSettings)EditorGUILayout.ObjectField("Vision Settings", _settings, typeof(VisionSettings), false);
            _imageFolder = EditorGUILayout.TextField("Image Folder", _imageFolder);

            if (GUILayout.Button("Run Batch Evaluation"))
            {
                if (!Directory.Exists(_imageFolder))
                {
                    Debug.LogWarning("[DetectorHarness] Folder does not exist.");
                    return;
                }
                using var detector = new SentisPersonDetector(_modelConfig, _settings);
                detector.Initialize();
                Debug.Log($"[DetectorHarness] Initialized state={detector.State}, backend={detector.Stats.ActiveBackend}, warmupMedianMs={detector.Stats.MedianWarmupMs:F2}");
            }
        }
    }

    public static class VisionRangeSceneCreator
    {
        [MenuItem("LightWars/Create Vision Range Scene (AR)")]
        public static void CreateARScene()
        {
            const string path = "Assets/Scenes/VisionRangeAR.unity";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            new GameObject("Bootstrap").AddComponent<Bootstrap>();
            new GameObject("AR Session").AddComponent<ARSession>();
            var originGo = new GameObject("XR Origin");
            originGo.AddComponent<XROrigin>();
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(originGo.transform, false);
            camGo.AddComponent<Camera>();
            camGo.AddComponent<ARCameraManager>();
            camGo.AddComponent<AROcclusionManager>();
            camGo.AddComponent<VisionDebugOverlay>();

            EditorSceneManager.SaveScene(scene, path);
            AssetDatabase.Refresh();
            Debug.Log($"[LightWars] Created Vision Range AR scene at {path}");
        }

        [MenuItem("LightWars/Create Vision Range Scene (Non-AR Sandbox)")]
        public static void CreateSandboxScene()
        {
            const string path = "Assets/Scenes/VisionRangeSandbox.unity";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            new GameObject("Bootstrap").AddComponent<Bootstrap>();
            var dbg = new GameObject("VisionDebug").AddComponent<VisionDebugOverlay>();
            dbg.Detector = new FakePersonDetector();
            dbg.Visible = true;

            EditorSceneManager.SaveScene(scene, path);
            AssetDatabase.Refresh();
            Debug.Log($"[LightWars] Created Vision Range Sandbox scene at {path}");
        }
    }
}
