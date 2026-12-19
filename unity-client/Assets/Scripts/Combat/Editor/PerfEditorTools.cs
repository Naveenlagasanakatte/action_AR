using System.IO;
using System.Text;
using LightWars.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LightWars.Combat.Editor
{
    public static class PerfEditorTools
    {
        [MenuItem("LightWars/Perf/Asset Audit")]
        public static void RunAssetAudit()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Light Wars AR — Asset Import Audit\n");
            sb.AppendLine("| Asset | Type | Violation / Status |");
            sb.AppendLine("| :--- | :--- | :--- |");

            int violations = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;
                if (imp.isReadable)
                {
                    sb.AppendLine($"| `{path}` | Texture2D | Read/Write Enabled (disable) |");
                    violations++;
                }
            }

            foreach (string guid in AssetDatabase.FindAssets("t:Mesh", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp != null && imp.isReadable)
                {
                    sb.AppendLine($"| `{path}` | Mesh | Read/Write Enabled (disable) |");
                    violations++;
                }
            }

            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as AudioImporter;
                if (imp != null && !imp.forceToMono)
                {
                    sb.AppendLine($"| `{path}` | AudioClip | Not forced to Mono for 3D spatial |");
                    violations++;
                }
            }

            if (violations == 0)
            {
                sb.AppendLine("| *All scanned assets* | — | Clean (0 violations) |");
            }

            string outPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "../docs/ASSET_AUDIT.md"));
            File.WriteAllText(outPath, sb.ToString());
            Debug.Log($"[LightWars] Asset Audit complete: {violations} violations -> {outPath}");
        }

        [MenuItem("LightWars/Create Soak Test Scene (Sandbox)")]
        public static void CreateSoakSandboxScene()
        {
            const string path = "Assets/Scenes/SoakSandbox.unity";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            new GameObject("Bootstrap").AddComponent<Bootstrap>();
            Camera.main.gameObject.AddComponent<SoakBot>();
            new GameObject("Burners_TEST_ONLY").AddComponent<SoakLoadBurners>();
            new GameObject("ShaderWarmup").AddComponent<ShaderWarmupService>();

            EditorSceneManager.SaveScene(scene, path);
            AssetDatabase.Refresh();
            Debug.Log($"[LightWars] Created Soak Sandbox scene at {path}");
        }
    }
}
