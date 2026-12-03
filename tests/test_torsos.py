import os
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import fixtures, json_lines, main, run_engine


class TorsosTest(unittest.TestCase):
    def test_only_a_creators_own_torsos_are_custom(self):
        with tempfile.TemporaryDirectory(prefix="purefx-torsos-") as tmp:
            root = fixtures(tmp) / "torsos"
            env = {**os.environ, "ARMFIT_ROCK": str(root / "rock"), "ARMFIT_BUNDLE": str(root / "bundle")}
            r = run_engine("packtorsos", "m", env=env)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            rows = {x["Key"]: x["Left"] for x in json_lines(r)[0]["torsos"]}
            self.assertEqual([k for k, left in rows.items() if left is None], ["arms_m:0", "arms_m:4"])
            self.assertIn("game arm", rows["arms_m:1"])
            self.assertIn("game arm", rows["arms_m:5"])
            self.assertIn("fitted copy of arms_m:0", rows["arms_m:2"])
            self.assertIn("gloves", rows["arms_m:3"])


if __name__ == "__main__":
    main()
