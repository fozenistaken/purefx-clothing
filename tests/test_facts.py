import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import fixtures, json_lines, local_config, main, run_engine


class Facts(unittest.TestCase):
    def test_shapes(self):
        with tempfile.TemporaryDirectory(prefix="purefx-facts-") as tmp:
            stream = fixtures(tmp) / "testpack" / "stream"
            names = ("lowr_000", "lowr_001", "accs_000", "jbib_000", "jbib_002")
            files = [stream / f"mp_m_freemode_01_testpack_m^{n}_u.ydd" for n in names]
            r = run_engine("facts", *files)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            trousers, legless, shorts, shirt, empty = json_lines(r)
            knee_to_ankle = lambda f: sum(f["leg"][14:23]) / 9
            self.assertGreater(knee_to_ankle(trousers), 0.9)
            self.assertEqual(knee_to_ankle(legless), 0)
            self.assertGreater(sum(shorts["ring"][19:22]) / 3, 0.9)
            self.assertGreater(shirt["share"]["torso"], 0.6)
            self.assertGreater(shirt["share"]["arm"], 0.1)
            self.assertAlmostEqual(sum(trousers["share"].values()), 1, places=3)
            self.assertEqual(empty["triangles"], 2)
            self.assertIn("police_badge_01", shirt["textures"])
            self.assertLess(trousers["low"], -0.9)

    def test_body_map_matches_the_game(self):
        cfg = local_config()
        lines = json_lines(run_engine("bodycheck", cfg["gta"]))
        self.assertEqual(lines, [{"gender": g, "differences": []} for g in "mf"])


if __name__ == "__main__":
    main()
