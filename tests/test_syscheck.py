import json
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import main, run_engine


def run_syscheck(*extra):
    r = run_engine("syscheck", *extra, timeout=120)
    return r, [l for l in r.stdout.splitlines() if l.startswith("{")]


class Syscheck(unittest.TestCase):
    def test_prints_one_json_line_and_exits_zero(self):
        r, lines = run_syscheck()
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertEqual(len(lines), 1, r.stdout)
        info = json.loads(lines[0])
        for key in ("ok", "os", "x64", "gpu", "d3d11", "featureLevel", "freeGB", "problems"):
            self.assertIn(key, info)
        self.assertIsInstance(info["freeGB"], dict)
        self.assertIsInstance(info["problems"], list)

    def test_this_pc_is_fine(self):
        _, lines = run_syscheck()
        info = json.loads(lines[0])
        self.assertTrue(info["ok"], info["problems"])
        self.assertTrue(info["x64"])
        self.assertTrue(info["d3d11"])
        self.assertTrue(info["gpu"])
        self.assertTrue(info["os"].startswith("Windows"))
        self.assertRegex(info["featureLevel"], r"^\d+_\d$")
        self.assertEqual(info["problems"], [])
        self.assertTrue(info["freeGB"])


if __name__ == "__main__":
    main()
