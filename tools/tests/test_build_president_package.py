import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
import zipfile


ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / 'mods/president/build_package.py'
ICONS = ROOT / 'unity/OpenBonk/Assets/Scripts/Assembly-CSharp/OpenBonkBundledCharacterIcons.cs'


class PresidentPackageTest(unittest.TestCase):
    def build(self, output, *extra):
        return subprocess.run([sys.executable, str(SCRIPT), '--output', str(output), *extra], capture_output=True)

    def test_package_is_reproducible_and_declares_every_file(self):
        with tempfile.TemporaryDirectory(prefix='openbonk-president-') as tmp:
            first, second = Path(tmp) / 'first.zip', Path(tmp) / 'second.zip'
            for output in (first, second):
                self.assertEqual(self.build(output).returncode, 0)
            self.assertEqual(first.read_bytes(), second.read_bytes())
            with zipfile.ZipFile(first) as archive:
                manifest = json.loads(archive.read('manifest.json'))
                self.assertEqual(set(archive.namelist()), {'manifest.json', *(item['path'] for item in manifest['files'])})
                for item in manifest['files']:
                    payload = archive.read(item['path'])
                    self.assertEqual((len(payload), hashlib.sha256(payload).hexdigest()), (item['size'], item['sha256']))
            self.assertEqual((manifest['api'], manifest['kind'], manifest['id']), (3, 'content', 'president'))
            self.assertEqual(manifest['weapon']['effect'], 'chainsaw')
            self.assertEqual(manifest['passive']['economy'], {'priceIncreaseReduction': 0.2, 'ignoreCreditCardPrices': True})
            self.assertNotIn('perLevel', manifest['passive'])
            before = first.read_bytes()
            self.assertNotEqual(self.build(first).returncode, 0)
            self.assertEqual(first.read_bytes(), before)

    def test_bundled_leaderboard_icon_matches_the_portrait(self):
        # OpenBonk ships the portrait so leaderboards show it without the mod.
        import base64
        portrait = base64.b64encode((ROOT / 'mods/president/content/portrait.png').read_bytes()).decode()
        self.assertIn('["president:president"] = "' + portrait + '"', ICONS.read_text(encoding='utf-8'))

    def test_missing_bundle_writes_nothing(self):
        with tempfile.TemporaryDirectory(prefix='openbonk-president-') as tmp:
            output = Path(tmp) / 'mod.zip'
            self.assertNotEqual(self.build(output, '--bundle', str(Path(tmp) / 'absent')).returncode, 0)
            self.assertFalse(output.exists())


if __name__ == '__main__':
    unittest.main()
