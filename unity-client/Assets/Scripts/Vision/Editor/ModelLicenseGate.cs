using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LightWars.Vision.Editor
{
    /// <summary>
    /// Build preprocessor that FAILS the build if any DetectorModelConfig with a ModelAsset
    /// has an empty/denylisted licenseSpdx or a mismatched SHA-256.
    /// </summary>
    public sealed class ModelLicenseGate : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        private static readonly string[] LicenseDenylist = { "AGPL", "GPL", "CC-NC", "CC-BY-NC", "-NC", "NONCOMMERCIAL", "RESEARCH" };

        public void OnPreprocessBuild(BuildReport report)
        {
            string[] guids = AssetDatabase.FindAssets("t:DetectorModelConfig");
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var cfg = AssetDatabase.LoadAssetAtPath<DetectorModelConfig>(path);
                if (cfg == null || cfg.modelAsset == null) continue;

                string modelPath = AssetDatabase.GetAssetPath(cfg.modelAsset);
                string actualSha = File.Exists(modelPath) ? ComputeFileSha256(modelPath) : string.Empty;
                if (!ValidateConfig(cfg.licenseSpdx, cfg.sha256, actualSha, out string err))
                {
                    throw new BuildFailedException($"[ModelLicenseGate] {path}: {err}");
                }
            }
        }

        public static bool ValidateConfig(string licenseSpdx, string expectedSha256, string actualSha256, out string error)
        {
            if (string.IsNullOrWhiteSpace(licenseSpdx))
            {
                error = "licenseSpdx is empty.";
                return false;
            }

            string upper = licenseSpdx.ToUpperInvariant();
            for (int i = 0; i < LicenseDenylist.Length; i++)
            {
                if (upper.Contains(LicenseDenylist[i]))
                {
                    error = $"licenseSpdx '{licenseSpdx}' matches denylist token '{LicenseDenylist[i]}'.";
                    return false;
                }
            }

            if (string.IsNullOrWhiteSpace(expectedSha256) ||
                !string.Equals(expectedSha256.Trim(), actualSha256?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                error = "Model file SHA-256 does not match DetectorModelConfig.sha256.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private static string ComputeFileSha256(string filePath)
        {
            using var sha = SHA256.Create();
            using var fs = File.OpenRead(filePath);
            byte[] hash = sha.ComputeHash(fs);
            return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        }
    }
}
