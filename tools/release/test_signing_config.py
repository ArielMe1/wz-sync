from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
SIGNPATH = "{http://signpath.io/artifact-configuration/v1}"


class SigningConfigTests(unittest.TestCase):
    """SignPath refuses to sign when the exe metadata differs from .signpath/artifact-configuration.xml."""

    def test_artifact_configuration_matches_the_launcher_metadata(self):
        project = ET.parse(ROOT / "src/WzSync.App/WzSync.App.csproj").getroot()
        properties = {element.tag: element.text for group in project.iter("PropertyGroup") for element in group}
        config = ET.parse(ROOT / ".signpath/artifact-configuration.xml").getroot()
        self.assertEqual(config.tag, SIGNPATH + "artifact-configuration")
        [archive] = list(config)
        self.assertEqual(archive.tag, SIGNPATH + "zip-file")
        [exe] = list(archive)
        self.assertEqual((exe.tag, exe.get("path")), (SIGNPATH + "pe-file", "WzSync.App.exe"))
        self.assertEqual([child.tag for child in exe], [SIGNPATH + "authenticode-sign"])

        self.assertEqual(exe.get("product-name"), "Wars & Zombies Sync")
        self.assertEqual(properties["Product"], exe.get("product-name"))
        # One <Version> sets product, file and assembly versions; no override and no +commit suffix may differ.
        self.assertEqual(properties["Version"], exe.get("product-version"))
        self.assertEqual(properties["Version"], exe.get("file-version"))
        self.assertEqual(properties["IncludeSourceRevisionInInformationalVersion"], "false")
        for override in ("FileVersion", "InformationalVersion", "AssemblyVersion", "VersionPrefix", "VersionSuffix"):
            self.assertNotIn(override, properties)


if __name__ == "__main__":
    unittest.main()
