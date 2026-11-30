import importlib.util
from pathlib import Path
import unittest


SCRIPT = Path(__file__).resolve().parents[1] / "generate-launcher-steam-inventory.py"
SPEC = importlib.util.spec_from_file_location("generate_launcher_steam_inventory", SCRIPT)
MODULE = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MODULE)


class LauncherSteamInventoryTest(unittest.TestCase):
    def test_java_inventory_matches_inputs(self):
        self.assertEqual(MODULE.OUTPUT.read_text(encoding="utf-8"), MODULE.render())

    def test_inventory_covers_the_validated_files(self):
        text = MODULE.render()
        for name in ("sharedassets1.assets", "sharedassets1.assets.resS", "globalgamemanagers.assets"):
            self.assertIn(f'"{name}"', text)


if __name__ == "__main__":
    unittest.main()
