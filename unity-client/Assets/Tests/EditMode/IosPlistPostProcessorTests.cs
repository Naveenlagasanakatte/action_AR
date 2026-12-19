using System.Xml.Linq;
using LightWars.AR.Editor;
using NUnit.Framework;

namespace LightWars.AR.Tests
{
    public class IosPlistPostProcessorTests
    {
        [Test]
        public void PatchPlistXml_IsIdempotentAndAddsRequiredKeys()
        {
            const string initial = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<plist version=""1.0"">
  <dict>
    <key>CFBundleName</key>
    <string>LightWars</string>
  </dict>
</plist>";

            string once = IosPlistPostProcessor.PatchPlistXml(initial);
            string twice = IosPlistPostProcessor.PatchPlistXml(once);

            Assert.AreEqual(once, twice, "Running plist patcher twice must be idempotent.");

            XDocument doc = XDocument.Parse(twice);
            XElement dict = doc.Root.Element("dict");
            int bonjourCount = 0;
            foreach (XElement k in dict.Elements("key"))
            {
                if (k.Value == "NSBonjourServices") bonjourCount++;
            }
            Assert.AreEqual(1, bonjourCount);
        }
    }
}
