using System.IO;
using LightWars.Core;
using LightWars.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LightWars.Combat.Editor
{
    /// <summary>
    /// Creates Assets/Scenes/WeaponRange.unity for testing blaster feel, bolts, audio, haptics,
    /// and HUD without AR hardware.
    /// </summary>
    public static class WeaponRangeSceneCreator
    {
        private const string ScenePath = "Assets/Scenes/WeaponRange.unity";

        [MenuItem("LightWars/Create Weapon Range Scene")]
        public static void CreateWeaponRangeScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath)!);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // Bootstrap
            var bootstrapGo = new GameObject("Bootstrap");
            bootstrapGo.AddComponent<Bootstrap>();

            // Camera + Blaster placeholder (0.25m real-world scale, TODO: replace with PBR model)
            Camera mainCam = Camera.main;
            var blasterGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blasterGo.name = "BlasterPlaceholder_TODO";
            blasterGo.transform.SetParent(mainCam.transform, false);
            blasterGo.transform.localScale = new Vector3(0.05f, 0.14f, 0.25f);
            blasterGo.AddComponent<BlasterViewmodel>();

            // Systems
            var systemsGo = new GameObject("CombatSystems");
            systemsGo.AddComponent<BoltSystem>();
            systemsGo.AddComponent<MuzzleFlashController>();
            systemsGo.AddComponent<WeaponAudioPlayer>();

            // HUD Root
            var hudGo = new GameObject("HUD");
            hudGo.AddComponent<HudController>();

            // Real-scale primitive targets (4m & 8m away)
            var droneTarget = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            droneTarget.name = "Target_Drone_0.42m_TODO";
            droneTarget.transform.position = new Vector3(-1.2f, 1.5f, 4.0f);
            droneTarget.transform.localScale = new Vector3(0.42f, 0.18f, 0.42f);

            var humanTarget = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            humanTarget.name = "Target_Human_1.75m_TODO";
            humanTarget.transform.position = new Vector3(1.5f, 0.9f, 8.0f);
            humanTarget.transform.localScale = new Vector3(0.5f, 0.875f, 0.35f);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"[LightWars] Created Weapon Range sandbox scene at {ScenePath}");
        }
    }
}
