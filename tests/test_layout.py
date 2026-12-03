import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent


class Layout(unittest.TestCase):
    def test_required_paths_exist(self):
        for rel in ["app/src", "app/ui", "engine/Pipe", "tools", "app/Cargo.toml", "engine/engine.csproj"]:
            self.assertTrue((ROOT / rel).exists(), f"missing {rel}")

    def test_work_folders_absent(self):
        for name in ["runs", "review", "sandbox", "debug", "mac"]:
            found = [p for p in ROOT.rglob(name) if p.is_dir() and not {"target", "bin", "obj", "third_party", ".git"} & set(p.parts)]
            self.assertEqual(found, [], f"work folder {name} must not be in the repo")


if __name__ == "__main__":
    sys.exit(0 if unittest.main(exit=False).result.wasSuccessful() else 1)
