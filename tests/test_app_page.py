import json
import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent


class AppPageTest(unittest.TestCase):
    def test_every_case(self):
        node = os.environ.get("PUREFX_NODE") or shutil.which("node")
        if not node:
            self.skipTest("needs Node")
        with tempfile.TemporaryDirectory(prefix="purefx-page-") as folder:
            r = subprocess.run([node, str(ROOT / "tests" / "page" / "app_check.mjs"), str(ROOT / "app" / "ui"), folder],
                               capture_output=True, text=True, encoding="utf-8", timeout=300)
        line = next((x for x in r.stdout.splitlines() if x.startswith("{")), None)
        self.assertIsNotNone(line, r.stdout + r.stderr)
        for name, error in json.loads(line).items():
            with self.subTest(name):
                self.assertIsNone(error, error)


if __name__ == "__main__":
    raise SystemExit(0 if unittest.main(exit=False).result.wasSuccessful() else 1)
