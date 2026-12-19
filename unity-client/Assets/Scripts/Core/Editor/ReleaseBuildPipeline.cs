#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LightWars.Core.Editor
{
    /// <summary>
    /// Repeatable Unity CLI release build pipeline for Android (APK / AAB) and iOS (Xcode project).
    /// Signing credentials are read exclusively from environment variables, never committed.
    /// </summary>
    public static class ReleaseBuildPipeline
    {
        private const string VersionName = "0.12.0-rc1";
        private const int BuildNumber = 12;

        [MenuItem("LightWars/Release/Build Android AAB")]
        public static void BuildAndroidAab()
        {
            BuildAndroid(buildAppBundle: true, outputPath: "Builds/Android/LightWarsAR-0.12.0-rc1.aab");
        }

        [MenuItem("LightWars/Release/Build Android APK")]
        public static void BuildAndroidApk()
        {
            BuildAndroid(buildAppBundle: false, outputPath: "Builds/Android/LightWarsAR-0.12.0-rc1.apk");
        }

        [MenuItem("LightWars/Release/Export iOS Xcode Project")]
        public static void BuildIosXcodeProject()
        {
            PlayerSettings.bundleVersion = VersionName;
            PlayerSettings.iOS.buildNumber = BuildNumber.ToString();

            string outDir = "Builds/iOS/XcodeProject";
            Directory.CreateDirectory(outDir);
            BuildReport report = BuildPipeline.BuildPlayer(
                GetEnabledScenes(),
                outDir,
                BuildTarget.iOS,
                BuildOptions.None);

            LogReport("iOS", outDir, report);
        }

        private static void BuildAndroid(bool buildAppBundle, string outputPath)
        {
            PlayerSettings.bundleVersion = VersionName;
            PlayerSettings.Android.bundleVersionCode = BuildNumber;
            EditorUserBuildSettings.buildAppBundle = buildAppBundle;

            string keystore = Environment.GetEnvironmentVariable("ANDROID_KEYSTORE_PATH");
            string storePass = Environment.GetEnvironmentVariable("ANDROID_KEYSTORE_PASS");
            string keyAlias = Environment.GetEnvironmentVariable("ANDROID_KEY_ALIAS");
            string keyPass = Environment.GetEnvironmentVariable("ANDROID_KEY_PASS");

            if (!string.IsNullOrEmpty(keystore) && !string.IsNullOrEmpty(storePass))
            {
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = keystore;
                PlayerSettings.Android.keystorePass = storePass;
                PlayerSettings.Android.keyaliasName = keyAlias;
                PlayerSettings.Android.keyaliasPass = keyPass;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? "Builds/Android");
            BuildReport report = BuildPipeline.BuildPlayer(
                GetEnabledScenes(),
                outputPath,
                BuildTarget.Android,
                BuildOptions.None);

            LogReport(buildAppBundle ? "Android AAB" : "Android APK", outputPath, report);
        }

        private static string[] GetEnabledScenes()
        {
            var scenes = EditorBuildSettings.scenes;
            var paths = new string[scenes.Length];
            for (int i = 0; i < scenes.Length; i++) paths[i] = scenes[i].path;
            return paths;
        }

        private static void LogReport(string target, string output, BuildReport report)
        {
            Debug.Log($"[ReleaseBuildPipeline] {target} -> {output} | Result={report.summary.result} | Errors={report.summary.totalErrors} | Warnings={report.summary.totalWarnings}");
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new Exception($"Build failed for {target}: {report.summary.result}");
            }
        }
    }
}
#endif
