using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI.Editor
{
    public static class MainUxSceneCreator
    {
        [MenuItem("LightWars/Create Main UX Scene")]
        public static void CreateMainUxScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var canvasGo = new GameObject("UXCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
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

            new GameObject("SplashScreen", typeof(RectTransform), typeof(SplashScreen)).transform.SetParent(safeArea.transform, false);
            new GameObject("OnboardingScreen", typeof(RectTransform), typeof(OnboardingScreen)).transform.SetParent(safeArea.transform, false);
            new GameObject("HomeHubScreen", typeof(RectTransform), typeof(HomeHubScreen)).transform.SetParent(safeArea.transform, false);
            new GameObject("ModeSelectionScreen", typeof(RectTransform), typeof(ModeSelectionScreen)).transform.SetParent(safeArea.transform, false);
            new GameObject("SafetyGateScreen", typeof(RectTransform), typeof(SafetyGateScreen)).transform.SetParent(safeArea.transform, false);
            new GameObject("SettingsScreen", typeof(RectTransform), typeof(SettingsScreen)).transform.SetParent(safeArea.transform, false);
            new GameObject("PrivacyExplainerScreen", typeof(RectTransform), typeof(PrivacyExplainerScreen)).transform.SetParent(safeArea.transform, false);

            EditorSceneManager.SaveScene(scene, "Assets/Scenes/MainUX.unity");
            Debug.Log("Created Assets/Scenes/MainUX.unity");
        }
    }
}
