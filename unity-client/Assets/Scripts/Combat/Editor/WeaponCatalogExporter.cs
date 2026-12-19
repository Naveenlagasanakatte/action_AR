using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace LightWars.Combat.Editor
{
    [Serializable]
    public sealed class WeaponCatalogRoot
    {
        public int schemaVersion = 1;
        public WeaponCatalogEntry[] weapons;
    }

    public static class WeaponCatalogExporter
    {
        private const string OutputRelativeToRepo = "../infra/seed/weapon_catalog.json";

        public static WeaponCatalogEntry[] GetDefaultStarterEntries() => new[]
        {
            new WeaponCatalogEntry
            {
                weaponId = "pistol",
                displayName = "Pulse Pistol",
                damage = 20,
                fireRateMs = 250,
                magSize = 12,
                reloadMs = 1200,
                unlockLevel = 1
            },
            new WeaponCatalogEntry
            {
                weaponId = "smg",
                displayName = "Arc SMG",
                damage = 12,
                fireRateMs = 80,
                magSize = 30,
                reloadMs = 1800,
                unlockLevel = 2
            },
            new WeaponCatalogEntry
            {
                weaponId = "rocket",
                displayName = "Photon Launcher",
                damage = 100,
                fireRateMs = 1500,
                magSize = 1,
                reloadMs = 2500,
                unlockLevel = 5
            }
        };

        public static string SerializeCatalog(WeaponCatalogEntry[] entries)
        {
            var root = new WeaponCatalogRoot { schemaVersion = 1, weapons = entries };
            return JsonUtility.ToJson(root, true);
        }

        public static WeaponCatalogRoot DeserializeCatalog(string json)
        {
            return JsonUtility.FromJson<WeaponCatalogRoot>(json);
        }

        [MenuItem("LightWars/Export Weapon Catalog")]
        public static void ExportWeaponCatalog()
        {
            string[] guids = AssetDatabase.FindAssets("t:WeaponDefinition");
            WeaponCatalogEntry[] entries;
            if (guids.Length > 0)
            {
                entries = new WeaponCatalogEntry[guids.Length];
                for (int i = 0; i < guids.Length; i++)
                {
                    string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                    var def = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(assetPath);
                    entries[i] = def.ToCatalogEntry();
                }
            }
            else
            {
                entries = GetDefaultStarterEntries();
            }

            string outPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", OutputRelativeToRepo));
            Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
            File.WriteAllText(outPath, SerializeCatalog(entries));
            Debug.Log($"[LightWars] Exported {entries.Length} weapons to {outPath}");
        }
    }
}
