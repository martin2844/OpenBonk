import contextlib
import importlib.util
import io
from pathlib import Path
import shutil
import tempfile
import unittest


SCRIPT = Path(__file__).resolve().parents[1] / "refresh-preserved-runtime.py"
SPEC = importlib.util.spec_from_file_location("refresh_preserved_runtime", SCRIPT)
MODULE = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MODULE)


class PreservedRuntimeRefreshTest(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory(prefix="openbonk-refresh-test-")
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.export = self.root / "export"
        self.preserved = self.root / "preserved"
        self.assets = self.root / "checkout/Assets"
        self.source = self.export / MODULE.MAIN
        self.target = self.preserved / MODULE.MAIN
        self.generated = self.target / MODULE.JAVA / "SplitExpectedData.java"
        self.put(self.generated, 'final class SplitExpectedData { static final String SHA256 = "' + "ab" * 32 + '"; }')
        self.put(self.source / "Il2CppOutputProject/Source/il2cppOutput/Il2CppCodeRegistration.cpp", "new code")
        self.stop_world = "/* start */\n" + "/* between */\n".join(anchor for _, anchor, _ in MODULE.IL2CPP_PATCH_POINTS) + "/* end */\n"
        self.put(self.source / "Il2CppOutputProject" / MODULE.BDWGC_STOP_WORLD, self.stop_world)
        self.put(self.target / "Il2CppOutputProject/stale.cpp", "old code")
        for name in MODULE.METADATA:
            self.put(self.source / "assets/bin/Data" / name, "new " + name)
            self.put(self.target / "assets/bin/Data" / name, "old " + name)
        self.launcher_sources = [
            "LauncherContentImporter.java", "LauncherImportError.java", "LauncherModImporter.java",
            "LauncherTouchPanel.java", "SplitDataLauncher.java",
        ]
        for name in self.launcher_sources:
            self.put(self.assets / "AndroidSplitLauncher" / name, "new " + name)
            self.put(self.target / MODULE.JAVA / name, "old " + name)
        # A broad source overlay would overwrite these sentinels.
        self.put(self.assets / "AndroidSplitLauncher/SplitExpectedData.java", 'SHA256 = "EMBEDDED";')
        self.put(self.assets / "Other/Unrelated.java", "checkout unrelated")
        self.put(self.target / MODULE.JAVA / "Unrelated.java", "generated unrelated")
        self.put(self.target / "assets/bin/Data/globalgamemanagers", "preserved registry")
        self.put(self.target / "assets/bin/Data/globalgamemanagers.assets.split0", "preserved game data")
        self.put(self.target / "assets/unity_obb_guid", "preserved OBB identity")
        self.put(self.preserved / "launcher/build.gradle", "preserved version and signing")
        self.put(self.preserved / "build.gradle", "// root\nplugins {\n    id 'x'\n}\n")
        self.put(self.preserved / "unityLibrary/build.gradle", "dependencies {\n    implementation project('ModPicker.androidlib')\n}\n")
        self.put(self.target / "AndroidManifest.xml", "<manifest>\n  <application>\n"
                 '    <activity android:name="com.unity3d.player.UnityPlayerGameActivity" android:process=":game" />\n'
                 "  </application>\n</manifest>\n")
        self.put(self.preserved / "launcher/src/main/AndroidManifest.xml",
                 '<manifest>\n  <uses-permission android:name="android.permission.INTERNET" />\n</manifest>\n')
        self.edited = {"build.gradle", "unityLibrary/build.gradle", "unityLibrary/src/main/AndroidManifest.xml",
                       "launcher/src/main/AndroidManifest.xml"}
        self.put(self.source / "assets/bin/Data/globalgamemanagers", "fresh incompatible registry")

    @staticmethod
    def put(path, text):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")

    def snapshot(self):
        return {str(p.relative_to(self.root)): p.read_bytes() for p in self.root.rglob("*") if p.is_file()}

    def refresh(self, **kwargs):
        with contextlib.redirect_stdout(io.StringIO()):
            MODULE.refresh(self.export, self.preserved, self.assets, **kwargs)

    @unittest.skipUnless(shutil.which("rsync"), "rsync is required for the real copy fixture")
    def test_refresh_preserves_generated_config_and_other_assets(self):
        before = self.snapshot()
        self.refresh()
        after = self.snapshot()
        allowed = {str((self.target / "assets/bin/Data" / name).relative_to(self.root)) for name in MODULE.METADATA}
        allowed.update(str((self.target / MODULE.JAVA / name).relative_to(self.root)) for name in self.launcher_sources)
        allowed.update(str((self.preserved / name).relative_to(self.root)) for name in self.edited)
        allowed.update(str((self.target / "assets/openbonk-diagnostic/notices" / p.name).relative_to(self.root)) for p in MODULE.STEAM_NOTICES.glob("*.txt"))
        il2cpp_prefix = str((self.target / "Il2CppOutputProject").relative_to(self.root)) + "/"
        for name in before.keys() | after.keys():
            if name not in allowed and not name.startswith(il2cpp_prefix):
                self.assertEqual(before.get(name), after.get(name), name)
        for name in MODULE.METADATA:
            self.assertEqual((self.target / "assets/bin/Data" / name).read_bytes(), ("new " + name).encode())
        for name in self.launcher_sources:
            self.assertEqual((self.target / MODULE.JAVA / name).read_bytes(), ("new " + name).encode())
        self.assertTrue((self.target / MODULE.JAVA / "SplitExpectedData.java").read_text().startswith("final class SplitExpectedData"))
        self.assertEqual((self.target / MODULE.JAVA / "Unrelated.java").read_text(), "generated unrelated")
        self.assertFalse((self.target / "Il2CppOutputProject/stale.cpp").exists())
        self.assertEqual((self.target / "Il2CppOutputProject/Source/il2cppOutput/Il2CppCodeRegistration.cpp").read_text(), "new code")

    @unittest.skipUnless(shutil.which("rsync"), "rsync is required for the real copy fixture")
    def test_refresh_patches_il2cpp_runtime(self):
        self.refresh()
        patched = (self.target / "Il2CppOutputProject" / MODULE.BDWGC_STOP_WORLD).read_text()
        for _, anchor, snippet in MODULE.IL2CPP_PATCH_POINTS:
            insert = (MODULE.IL2CPP_PATCHES / snippet).read_text()
            self.assertEqual(patched.count(insert + anchor), 1, snippet)
        self.assertTrue(patched.startswith("/* start */\n") and patched.endswith("/* end */\n"))
        # The export itself is left as Unity wrote it.
        self.assertEqual((self.source / "Il2CppOutputProject" / MODULE.BDWGC_STOP_WORLD).read_text(), self.stop_world)

    @unittest.skipUnless(shutil.which("rsync"), "rsync is required for the real copy fixture")
    def test_steam_build_setup_is_applied_once(self):
        self.refresh()
        first = {name: (self.preserved / name).read_text() for name in self.edited}
        self.assertIn("in.dragonbra:javasteam:1.8.0", first["unityLibrary/build.gradle"])
        self.assertTrue(first["build.gradle"].index("com.android.tools:r8:") < first["build.gradle"].index("plugins {"))
        self.assertIn("LauncherSteamSyncJob", first["unityLibrary/src/main/AndroidManifest.xml"])
        self.assertIn('android:name="com.megabonk.launcher.OpenBonkGameActivity" android:process=":game"',
                      first["unityLibrary/src/main/AndroidManifest.xml"])
        self.assertNotIn("com.unity3d.player.UnityPlayerGameActivity", first["unityLibrary/src/main/AndroidManifest.xml"])
        self.assertIn("ACCESS_NETWORK_STATE", first["launcher/src/main/AndroidManifest.xml"])
        notices = list((self.target / "assets/openbonk-diagnostic/notices").glob("*.txt"))
        self.assertTrue(notices)
        self.refresh()
        self.assertEqual(first, {name: (self.preserved / name).read_text() for name in self.edited})

    def test_missing_build_setup_anchor_fails_before_any_mutation(self):
        self.put(self.preserved / "unityLibrary/build.gradle", "dependencies {\n}\n")
        before = self.snapshot()
        with self.assertRaisesRegex(ValueError, "Project edit"):
            self.refresh()
        self.assertEqual(before, self.snapshot())

    def test_missing_il2cpp_anchor_fails_before_any_mutation(self):
        _, anchor, _ = MODULE.IL2CPP_PATCH_POINTS[1]
        for text in (self.stop_world.replace(anchor, ""), self.stop_world + anchor):
            with self.subTest(count=text.count(anchor)):
                self.put(self.source / "Il2CppOutputProject" / MODULE.BDWGC_STOP_WORLD, text)
                before = self.snapshot()
                with self.assertRaisesRegex(ValueError, "IL2CPP patch"):
                    self.refresh()
                self.assertEqual(before, self.snapshot())

    def test_placeholder_fails_before_any_mutation(self):
        for value in ("EMBEDDED", "UNRESOLVED", "", "0" * 64):
            with self.subTest(value=value):
                self.put(self.generated, f'final class SplitExpectedData {{ static final String SHA256 = "{value}"; }}')
                before = self.snapshot()
                with self.assertRaisesRegex(ValueError, "generated SHA256"):
                    self.refresh()
                self.assertEqual(before, self.snapshot())

    def test_missing_source_fails_before_any_mutation(self):
        shutil.rmtree(self.assets / "AndroidSplitLauncher")
        before = self.snapshot()
        with self.assertRaisesRegex(ValueError, "Missing launcher Java sources"):
            self.refresh()
        self.assertEqual(before, self.snapshot())

    @unittest.skipUnless(shutil.which("rsync"), "rsync is required for the real copy fixture")
    def test_new_launcher_source_is_added(self):
        self.put(self.assets / "AndroidSplitLauncher/LauncherNew.java", "new class")
        self.refresh()
        self.assertEqual((self.target / MODULE.JAVA / "LauncherNew.java").read_text(), "new class")

    @unittest.skipUnless(shutil.which("rsync"), "rsync is required by the helper")
    def test_dry_run_changes_nothing(self):
        before = self.snapshot()
        self.refresh(dry_run=True)
        self.assertEqual(before, self.snapshot())


if __name__ == "__main__":
    unittest.main()
