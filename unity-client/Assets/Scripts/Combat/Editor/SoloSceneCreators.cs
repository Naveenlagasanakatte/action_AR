using System.IO;
using LightWars.AR.Realism;
using LightWars.Combat.Solo;
using LightWars.Core;
using LightWars.UI;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace LightWars.Combat.Editor
{
    /// <summary>
    /// Generates Solo Sandbox (non-AR, fake planes/depth + mouse-look) and Solo AR scenes.
    /// Run each menu item once in Unity 6 Editor.
    /// </summary>
    public static class SoloSceneCreators
    {
        [MenuItem("LightWars/Create Solo Sandbox Scene")]
        public static void CreateSoloSandboxScene()
        {
            const string path = "Assets/Scenes/SoloSandbox.unity";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var bootstrap = new GameObject("Bootstrap");
            bootstrap.AddComponent<Bootstrap>();

            var systems = new GameObject("SoloSystems");
            systems.AddComponent<BoltSystem>();
            systems.AddComponent<ImpactDecalAndExplosionPool>();
            systems.AddComponent<DroneAudioPool>();
            systems.AddComponent<WeaponAudioPlayer>();

            var arena = new GameObject("ArenaRoot");
            var sampleDrone = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sampleDrone.name = "Drone_Scout_0.30m_TODO";
            sampleDrone.transform.SetParent(arena.transform);
            sampleDrone.transform.position = new Vector3(0f, 1.4f, 3.5f);
            sampleDrone.transform.localScale = Vector3.one * 0.30f;
            sampleDrone.AddComponent<DroneVisualRig>();

            var hud = new GameObject("SoloHUD");
            hud.AddComponent<HudController>();
            hud.AddComponent<DamageFeedbackUI>();
            hud.AddComponent<SoloRunUI>();

            EditorSceneManager.SaveScene(scene, path);
            AssetDatabase.Refresh();
            Debug.Log($"[LightWars] Created Solo Sandbox scene at {path}");
        }

        [MenuItem("LightWars/Create Solo AR Scene")]
        public static void CreateSoloARScene()
        {
            const string path = "Assets/Scenes/SoloAR.unity";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var bootstrap = new GameObject("Bootstrap");
            bootstrap.AddComponent<Bootstrap>();

            var sessionGo = new GameObject("AR Session");
            sessionGo.AddComponent<ARSession>();

            var originGo = new GameObject("XR Origin");
            var origin = originGo.AddComponent<XROrigin>();
            var offset = new GameObject("Camera Offset");
            offset.transform.SetParent(originGo.transform, false);
            origin.CameraFloorOffsetObject = offset;

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(offset.transform, false);
            var cam = camGo.AddComponent<Camera>();
            origin.Camera = cam;
            camGo.AddComponent<ARCameraManager>().requestedLightEstimation =
                LightEstimation.AmbientIntensity | LightEstimation.AmbientColor | LightEstimation.MainLightDirection;
            camGo.AddComponent<ARCameraBackground>();
            camGo.AddComponent<AROcclusionManager>().requestedEnvironmentDepthMode = EnvironmentDepthMode.Best;
            originGo.AddComponent<ARPlaneManager>().requestedDetectionMode =
                PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;

            var realism = new GameObject("ARRealism");
            realism.AddComponent<AROcclusionController>();
            realism.AddComponent<ARLightingController>();

            var systems = new GameObject("SoloSystems");
            systems.AddComponent<BoltSystem>();
            systems.AddComponent<ImpactDecalAndExplosionPool>();
            systems.AddComponent<DroneAudioPool>();
            systems.AddComponent<WeaponAudioPlayer>();

            var hud = new GameObject("SoloHUD");
            hud.AddComponent<HudController>();
            hud.AddComponent<DamageFeedbackUI>();
            hud.AddComponent<SoloRunUI>();

            EditorSceneManager.SaveScene(scene, path);
            AssetDatabase.Refresh();
            Debug.Log($"[LightWars] Created Solo AR scene at {path}");
        }
    }
}
