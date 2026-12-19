using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
#if UNITY_IOS
using UnityEditor.iOS.Xcode;
#endif

namespace LightWars.AR.Editor
{
    /// <summary>
    /// Idempotently injects required iOS Info.plist privacy usage descriptions and Bonjour service
    /// for Light Wars AR on iOS builds. Core XML patching is also exposed for EditMode testing.
    /// </summary>
    public sealed class IosPlistPostProcessor : IPostprocessBuildWithReport
    {
        public int callbackOrder => 100;

        public static readonly (string Key, string Value)[] RequiredStrings =
        {
            ("NSCameraUsageDescription", "Light Wars AR uses the camera to render AR targets and detect hits on-device."),
            ("NSMotionUsageDescription", "Light Wars AR uses motion sensors to stabilize weapon aim and AR tracking."),
            ("NSLocalNetworkUsageDescription", "Light Wars AR uses local network discovery for nearby multiplayer matches."),
            ("NSLocationWhenInUseUsageDescription", "Light Wars AR uses approximate location only for nearby match discovery.")
        };

        public const string BonjourService = "_lightwars._udp";

        public void OnPostprocessBuild(BuildReport report)
        {
#if UNITY_IOS
            if (report.summary.platform != BuildTarget.iOS) return;

            string plistPath = Path.Combine(report.summary.outputPath, "Info.plist");
            if (!File.Exists(plistPath)) return;

            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            PatchPlistDocument(plist);
            plist.WriteToFile(plistPath);

            // Weak-link CoreHaptics.framework so devices/OS versions without it still launch cleanly
            string pbxPath = PBXProject.GetPBXProjectPath(report.summary.outputPath);
            if (File.Exists(pbxPath))
            {
                var pbx = new PBXProject();
                pbx.ReadFromFile(pbxPath);
                string mainTarget = pbx.GetUnityMainTargetGuid();
                string frameworkTarget = pbx.GetUnityFrameworkTargetGuid();
                pbx.AddFrameworkToProject(mainTarget, "CoreHaptics.framework", true);
                pbx.AddFrameworkToProject(frameworkTarget, "CoreHaptics.framework", true);
                pbx.WriteToFile(pbxPath);
            }
#endif
        }

#if UNITY_IOS
        public static void PatchPlistDocument(PlistDocument plist)
        {
            PlistElementDict root = plist.root;
            foreach (var (key, value) in RequiredStrings)
            {
                root.SetString(key, value);
            }

            PlistElementArray bonjour = root["NSBonjourServices"]?.AsArray() ?? root.CreateArray("NSBonjourServices");
            bool exists = false;
            for (int i = 0; i < bonjour.values.Count; i++)
            {
                if (bonjour.values[i].AsString() == BonjourService)
                {
                    exists = true;
                    break;
                }
            }
            if (!exists)
            {
                bonjour.AddString(BonjourService);
            }
        }
#endif

        /// <summary>
        /// Platform-independent XML plist patcher so idempotency can be unit-tested on any OS.
        /// </summary>
        public static string PatchPlistXml(string plistXml)
        {
            XDocument doc = XDocument.Parse(plistXml);
            XElement dict = doc.Root?.Element("dict");
            if (dict == null) return plistXml;

            foreach (var (key, value) in RequiredStrings)
            {
                SetOrReplaceString(dict, key, value);
            }

            EnsureBonjourArray(dict, BonjourService);
            return doc.ToString();
        }

        private static void SetOrReplaceString(XElement dict, string key, string value)
        {
            XElement existingKey = FindKeyElement(dict, key);
            if (existingKey != null && existingKey.NextNode is XElement next && next.Name == "string")
            {
                next.Value = value;
                return;
            }

            dict.Add(new XElement("key", key));
            dict.Add(new XElement("string", value));
        }

        private static void EnsureBonjourArray(XElement dict, string service)
        {
            XElement existingKey = FindKeyElement(dict, "NSBonjourServices");
            XElement arrayEl;
            if (existingKey != null && existingKey.NextNode is XElement next && next.Name == "array")
            {
                arrayEl = next;
            }
            else
            {
                dict.Add(new XElement("key", "NSBonjourServices"));
                arrayEl = new XElement("array");
                dict.Add(arrayEl);
            }

            foreach (XElement item in arrayEl.Elements("string"))
            {
                if (item.Value == service) return;
            }

            arrayEl.Add(new XElement("string", service));
        }

        private static XElement FindKeyElement(XElement dict, string key)
        {
            foreach (XElement el in dict.Elements("key"))
            {
                if (el.Value == key) return el;
            }
            return null;
        }
    }
}
