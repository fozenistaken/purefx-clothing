import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import fixtures, json_lines, main, run_engine

EXPECTED = {
    "4:0": [], "4:1": [("legless", {"addLegs": True})], "8:0": [("wrongSlot", {"slot": 4})], "8:1": [], "8:2": [("wrongSlot", {"slot": 9})],
    "11:0": [], "11:1": [], "11:2": [("empty", {"hide": True})], "11:3": [], "p0:0": [],
}
PREFIX = {"4": "lowr", "8": "accs", "11": "jbib", "p0": "p_head"}


class DetectTest(unittest.TestCase):
    def test_every_fixture_piece(self):
        with tempfile.TemporaryDirectory(prefix="purefx-detect-") as tmp:
            root = fixtures(tmp)
            stream = root / "testpack" / "stream"

            def finds(coll, piece, file_piece=None, *extra):
                slot, n = (file_piece or piece).split(":")
                name = f"mp_m_freemode_01{'_p' if slot[0] == 'p' else ''}_testpack_m^{PREFIX[slot]}_{int(n):03d}{'' if slot[0] == 'p' else '_u'}.ydd"
                r = run_engine("detect", f"m:{coll}:{piece}", stream / name, *extra)
                self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
                return json_lines(r)[0]["finds"]

            for piece, expected in EXPECTED.items():
                got = finds("testpack_m", piece)
                self.assertEqual([(f["kind"], f["suggest"]) for f in got], expected, piece)
                for f in got:
                    self.assertTrue(f["reason"])
                    self.assertTrue(0 < f["confidence"] <= 1)
            self.assertIn("2 triangles", finds("testpack_m", "11:2")[0]["reason"])
            self.assertEqual(finds("base", "11:15", "11:2", "game"), [])
            self.assertEqual([f["kind"] for f in finds("mp_m_2023_01", "11:15", "11:2", "game")], ["empty"])
            self.assertEqual(finds("mp_m_2023_01", "8:0", "8:0", "game"), [])
            for slot in ("5", "9", "10"):
                self.assertEqual([f["suggest"] for f in finds("testpack_m", f"{slot}:0", "8:0")], [{"slot": 4}])

            def stiff(key, *extra, model="stiff"):
                r = run_engine("detect", key, root / "tags" / f"{model}.ydd", *extra)
                self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
                return json_lines(r)[0]["finds"]

            found = stiff("f:testpack_f:11:25")
            self.assertEqual([(f["kind"], f["suggest"]) for f in found], [("stiff", {"hide": True})])
            self.assertIn("Doesn't move with the body", found[0]["reason"])
            self.assertEqual(stiff("f:mp_f_2023_01:11:25", "game"), [])
            self.assertEqual(stiff("f:testpack_f:p0:25"), [])
            self.assertEqual(stiff("m:testpack_m:5:95", model="gear"), [])
            self.assertEqual(stiff("f:testpack_f:11:25", model="crop"), [])


if __name__ == "__main__":
    main()
