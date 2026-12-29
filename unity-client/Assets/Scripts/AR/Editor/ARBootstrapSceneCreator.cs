using System.IO;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace LightWars.AR.Editor
{
    /// <summary>
    /// Generates Assets/Scenes/ARBootstrap.unity cleanly via Unity Editor APIs
    /// so we never hand-edit brittle Unity scene YAML.
    /// </summary>
    public static class ARBootstrapSceneCreator
    {
        private const string ScenePath = "Assets/Scenes/ARBootstrap.unity";

        [MenuItem("LightWars/Create AR Bootstrap Scene")]
        public static void CreateARBootstrapScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath)!);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ARSession
            var sessionGo = new GameObject("AR Session");
            sessionGo.AddComponent<ARSession>();
            sessionGo.AddComponent<ARInputManager>();

            // XR Origin + AR Camera
            var originGo = new GameObject("XR Origin");
            var xrOrigin = originGo.AddComponent<XROrigin>();

            var cameraOffset = new GameObject("Camera Offset");
            cameraOffset.transform.SetParent(originGo.transform, false);
            xrOrigin.CameraFloorOffsetObject = cameraOffset;

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(cameraOffset.transform, false);
            var cam = camGo.AddComponent<UnityEngine.Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 100f;
            xrOrigin.Camera = cam;

            var camManager = camGo.AddComponent<ARCameraManager>();
            camManager.requestedLightEstimation = LightEstimation.AmbientIntensity |
                                                  LightEstimation.AmbientColor |
                                                  LightEstimation.MainLightDirection |
                                                  LightEstimation.MainLightIntensity;
            camGo.AddComponent<ARCameraBackground>();

            var occlusionManager = camGo.AddComponent<AROcclusionManager>();
            occlusionManager.requestedEnvironmentDepthMode = EnvironmentDepthMode.Best;

            var planeManager = originGo.AddComponent<ARPlaneManager>();
            planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"[LightWars] Created AR Bootstrap scene at {ScenePath}");
        }
    }
}
