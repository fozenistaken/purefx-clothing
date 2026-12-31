import struct
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import main, run_engine
from test_shirtcheck import tube, write_bin

UPPER_ARM = 40
ARM = tube(0.05, rows=25)


def sleeve(upto, radius=0.056):
    pts, tris = tube(radius, rows=50)
    return pts, [t for t in tris if max(pts[i][2] for i in t) < upto + 0.001]


class Sleeve(unittest.TestCase):
    """An arm 5 cm round the middle and 50 cm long; sleeves cover it from below."""

    def points(self, *tops, bone=UPPER_ARM):
        with tempfile.TemporaryDirectory(prefix="purefx-sleeve-") as tmp:
            arm, cloth = Path(tmp) / "arm.bin", [Path(tmp) / f"top_{i}.bin" for i in range(len(tops))]
            write_bin(arm, ARM)
            data, n = bytearray(arm.read_bytes()), len(ARM[0])
            data[8 + 12 * n:8 + 16 * n] = bytes([bone, 0, 0, 0] * n)
            arm.write_bytes(data)
            for f, t in zip(cloth, tops):
                write_bin(f, t)
            r = run_engine("sleevehidden", arm, *cloth)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            return {tuple(round(x, 3) for x in ARM[0][int(i)]) for i in r.stdout.split("hidden:")[1].split()}

    def hidden(self, *tops, **kw):
        return {p[2] for p in self.points(*tops, **kw)}

    def test_skin_deep_in_the_sleeve_goes_and_the_hem_keeps_its_skin(self):
        gone = self.hidden(sleeve(0.4))
        self.assertIn(0.2, gone)
        self.assertLess(max(gone), 0.36)

    def test_an_arm_two_tops_wear_keeps_what_one_of_them_shows(self):
        self.assertLess(max(self.hidden(sleeve(0.4), sleeve(0.3))), 0.26)

    def test_a_bare_arm_stays_whole(self):
        self.assertEqual(self.hidden(sleeve(0.4), sleeve(0.02)), set())

    def test_skin_that_pokes_through_the_sleeve_is_not_bare(self):
        pts, tris = sleeve(0.4)
        dent = [(x * 0.8, y * 0.8, z) if x > 0.04 and 0.15 < z < 0.25 else (x, y, z) for x, y, z in pts]
        self.assertIn(0.2, self.hidden((dent, tris)))

    def test_a_hole_in_the_sleeve_keeps_its_skin(self):
        pts, tris = sleeve(0.4)
        torn = [t for t in tris if not all(pts[i][0] > 0 and 0.17 < pts[i][2] < 0.23 for i in t)]
        kept = self.points((pts, tris)) - self.points((pts, torn))
        self.assertTrue(any(p[0] > 0.04 and p[2] == 0.2 for p in kept))
        self.assertEqual({p[2] for p in kept if not 0.1 < p[2] < 0.3}, set())

    def test_the_body_is_not_cut(self):
        self.assertEqual(self.hidden(sleeve(0.4), bone=0), set())


if __name__ == "__main__":
    main()
